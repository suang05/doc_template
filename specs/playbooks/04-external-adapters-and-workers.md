# Playbook 04 — External Adapters, FusionCache (HybridCache), SSRF & Workers

<scope>
DocumentId: playbook-04-external-adapters-and-workers
Role: Execution guide for Gotenberg, MinIO, Risk-Tiered HybridCache (FusionCache MIT + Redis Backplane), External Tenant SQL SSRF, Outgoing Webhooks, Email, Background Workers, Polly v8 resilience, and Observability.
CompanionContracts: `../contracts/config-and-env.md`, `../contracts/api-wire-and-errors.md`
</scope>

---

## 1. Adapter Purity, DI Lifetimes & Fail-Fast Options

- **Adapter Boundary:** Consume external services strictly through Application Ports (`Common/Interfaces/` or `Features/{Module}/Abstractions/`). Never leak SDK types (`MinioClient`, `IConnectionMultiplexer`, `HttpResponseMessage`) outside `SmkDoc.Infrastructure`.

| DI Lifetime | Canonical Types | Mandatory Precautions |
|---|---|---|
| `Singleton` | `TimeProvider.System`, `RecyclableMemoryStreamManager`, `HybridCache` (`FusionCache`), `IConnectionMultiplexer`, `FrozenDictionary` factories, `IOptions<T>`, `BackgroundService` | 100% thread-safe; **Captive Dependency Ban** (never inject `Scoped` into `Singleton`). |
| `Scoped` | `AppDbContext`, `IUnitOfWork`, `ITenantContext`, `ITenantScope`, `IIdempotencyScope`, Repositories, ReadModels, MediatR Handlers/Behaviors, Engines | Never run `Task.WhenAll` concurrently on the same `AppDbContext`; Workers create a fresh `AsyncServiceScope` per job. |
| `Transient` | Stateless `IValidator<T>`, typed `HttpClient` adapters via `AddHttpClient<TIfc, TImpl>()` | Never resolve `IDisposable` transients from root provider; never `new HttpClient()`. |

```csharp
public sealed class GotenbergOptions
{
    public const string SectionName = "Gotenberg";
    [Required, Url] public string BaseUrl { get; init; } = string.Empty;
    [Range(1, 32)] public int MaxConcurrentRenders { get; init; } = 4;
    [Range(5, 120)] public int TimeoutSeconds { get; init; } = 30;
}
// Registration: services.AddOptions<GotenbergOptions>().BindConfiguration(GotenbergOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
```

---

## 2. Gotenberg 8 & MinIO S3 Streaming Adapters

- **Gotenberg 8 (`IPdfRenderer`):** Runs on zero-egress `gotenberg-net` (`--chromium-disable-javascript=true`, `--chromium-deny-private-ips=true`). HTML-to-PDF uses `/forms/chromium/convert/html` (`index.html`, optional `header.html`/`footer.html`, `RenderProfile` page params, `printBackground=true`, `preferCssPageSize=true`, sanitized tenant font filenames cached at `/tmp/smk-font-cache/{sha256Hex}`). Office-to-PDF uses `/forms/libreoffice/convert`.
- **MinIO S3 (`IStoragePort`):** Stream-only `PutObject`/`GetObject` with `x-amz-meta-sha256`. Follow canonical keys in `contracts/config-and-env.md §4.1`. Stream downloads through `SmkDoc.Api` (`FileStreamResult`) — never return internal `minio:9000` presigned URLs.

```csharp
public sealed class GotenbergPdfRenderer(HttpClient httpClient) : IPdfRenderer
{
    public async Task<Stream> RenderHtmlToPdfAsync(Stream htmlStream, CancellationToken ct)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StreamContent(htmlStream, bufferSize: 65_536), "files", "index.html");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/forms/chromium/convert/html") { Content = form };

        var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
        {
            response.Dispose();
            throw new ExternalServiceException("Gotenberg rendering engine failed.", ErrorCodes.RenderEngineUnavailable);
        }
        var contentStream = await response.Content.ReadAsStreamAsync(ct);
        return new ResponseDisposingStream(contentStream, response); // Disposes HttpResponseMessage when stream closes
    }
}
```

---

## 3. Risk-Tiered Redis 7 Caching (`FusionCache` MIT `.AsHybridCache()` + Backplane)

Configure `StackExchange.Redis` with `AbortOnConnectFail = false`, `ConnectTimeout = 1000`, `SyncTimeout = 500`, `AsyncTimeout = 500`. Redis is NEVER a System of Record.
Wire **`ZiggyCreatures.FusionCache` (MIT)** with **`FusionCacheBackplane`** (Redis) as the `.NET 10 HybridCache` provider so calling standard `await hybridCache.RemoveAsync(key, ct)` automatically clears L2 Redis AND evicts L1 RAM across every API/Worker pod in `< 20 ms`.

| Tier / Cache Domain | Key Pattern | Mechanism & TTL | Invalidation & Outage Mode |
|---|---|---|---|
| **Tier A: Auth & Tenant Status** | `smk:auth:key:{keyPrefix}`<br>`smk:auth:user:{userId}`<br>`smk:tenant:status:{tenantId}` | `HybridCache` with **`DisableLocalCache`** (L2 Redis only, `10m`) | 0ms cross-pod revocation staleness; **`Fallback-to-DB`** on `RedisException` (never bypass auth). |
| **Tier B: Published Template / Font / Dataset** | `smk:tpl:pub:{tenantId}:{slug}`<br>`smk:font:cat:{tenantId}`<br>`smk:ds:{tenantId}:{datasetId}:v{version}:{sha256}` | L1+L2 `HybridCache` (`L1: 30s-10m`, `L2: 60s-24h`) | Outbox/Command calls `RemoveAsync(key)` or `RemoveByTagAsync("ds-tag:{tenantId}:{datasetId}")` (version-stamped Dataset key guarantees 0ms staleness); FusionCache Redis Backplane evicts L1 across all pods; **`Fallback-to-DB`**. |
| **Ephemeral `StagedTemplate`** | `smk:staged:{tenantId}:{stagedId}` | `IDistributedCache` (`30m` sliding) | Consumed on commit; **`Fail-Fast (503)`** if Redis down. |
| **Distributed Rate Limiter** | `smk:rl:{policy}:{partitionKey}` | Redis Lua window (`10s-60s`) | **`Fail-Open (Allow)`** + `Warning` log on outage. |

```csharp
// Composition Root (SmkDoc.Infrastructure/Caching/CachingServiceExtensions.cs) — shared IConnectionMultiplexer
services.AddFusionCache()
    .WithOptions(o => { o.BackplaneChannelPrefix = $"{instanceName}fc"; o.DistributedCacheCircuitBreakerDuration = TimeSpan.FromSeconds(5); })
    .WithDefaultEntryOptions(o => { o.ReThrowDistributedCacheExceptions = false; o.ReThrowBackplaneExceptions = false; })
    .WithSystemTextJsonSerializer()
    .WithDistributedCache(sp => new RedisCache(new RedisCacheOptions { ConnectionMultiplexerFactory = () => Task.FromResult(sp.GetRequiredService<IConnectionMultiplexer>()), InstanceName = instanceName }))
    .WithBackplane(sp => new RedisBackplane(new RedisBackplaneOptions { ConnectionMultiplexerFactory = () => Task.FromResult(sp.GetRequiredService<IConnectionMultiplexer>()) }))
    .AsHybridCache(); // Standard .NET 10 HybridCache DI registration with real cross-pod L1 backplane

// Tier A Security Lookup Option (zero L1 staleness on ApiKeyRevoked / TenantSuspended):
private static readonly HybridCacheEntryOptions TierASecurityOptions = new()
{
    Expiration = TimeSpan.FromMinutes(10),
    Flags = HybridCacheEntryFlags.DisableLocalCache
};
```

---

## 4. External Tenant SQL (`ISqlDriverStrategy`), Webhooks & Email

- **5-Step Tenant SQL & SSRF Protocol (`IDatasetExecutionPort`):**
  1. Decrypt `DataConnection.EncryptedConnectionString` (`v{keyId}:...`) via `EncryptionOptions.KeyRing`.
  2. Resolve DNS via `IConnectionHostValidator`: normalize IPv4-mapped IPv6 (`::ffff:x.x.x.x`), block loopback/link-local/metadata/internal Docker subnets, allow RFC 1918 strictly if matched by `Tenant.AllowedEgressCidrs` (violation -> `403 EGRESS_DENIED`, coarsened).
  3. **Pin Validated IP + TLS Hostname:** Connect to pinned IP with TLS cert check against original hostname; **`Pooling = false`**, `ConnectTimeout = 5s`, `CommandTimeout = 15s`.
  4. **Provider-Specific Read-Only Enforcement:**
     - `PostgreSql` (`Npgsql`): `BEGIN TRANSACTION READ ONLY;`
     - `MySql` (`MySqlConnector`): `START TRANSACTION READ ONLY;`
     - `SqlServer` (`Microsoft.Data.SqlClient`): `HostNameInCertificate = originalHost`, `ApplicationIntent = ReadOnly`, Read-Only AST guard (single `SELECT`/`WITH` only; ban `;`/`EXEC`/DML/DDL), and mandatory `db_datareader`-only DB login (verified on `:test`).
  5. Stream `<= 10,000` rows max (`422 DATASET_ROW_LIMIT_EXCEEDED`).
- **Outgoing Webhooks (`IWebhookDispatcher`):** Sign `{unixTs}.{rawJsonBody}` with HMAC-SHA256 (`X-SmkDoc-Event`, `X-SmkDoc-Delivery-Id`, `X-SmkDoc-Signature: t={unixTs},v1={hmacHex}`). Enforce SSRF IP-pinning in `HttpClient`:

```csharp
services.AddHttpClient<IWebhookDispatcher, HttpWebhookDispatcher>()
    .ConfigurePrimaryHttpMessageHandler(sp =>
    {
        var validator = sp.GetRequiredService<IConnectionHostValidator>();
        return new SocketsHttpHandler
        {
            AllowAutoRedirect = false, // Blocks 302 redirect SSRF into internal services
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            ConnectCallback = async (ctx, ct) =>
            {
                var pinnedIp = await validator.ResolveAndPinWebhookHostAsync(ctx.DnsEndPoint.Host, ct);
                var socket = new Socket(pinnedIp.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try { await socket.ConnectAsync(pinnedIp, ctx.DnsEndPoint.Port, ct); return new NetworkStream(socket, ownsSocket: true); }
                catch { socket.Dispose(); throw; }
            }
        };
    })
    .AddResilienceHandler("webhook", ...);
```
- **Email (`IEmailSender`):** Outbox-triggered async TLS SMTP/API (`10s` timeout); never called synchronously in HTTP threads.

---

## 5. Resilient Scoped `BackgroundService` Workers & Batch Isolation

`SmkDoc.Worker` binds `WorkerOptions.EnabledRoles` (`BatchJobProcessor`, `OutboxRelay`, `RetentionCleanup`) and bounds parallel work via `MaxConcurrentJobs`. Wrap every loop in outer `try/catch` so transient DB glitches never kill the host:

```csharp
protected override async Task ExecuteAsync(CancellationToken stoppingToken)
{
    while (!stoppingToken.IsCancellationRequested)
    {
        try
        {
            var claimed = await jobQueue.TryClaimNextJobAsync(stoppingToken); // Calls fn_claim_next_document_job
            if (claimed is null) { await Task.Delay(TimeSpan.FromMilliseconds(500), timeProvider, stoppingToken); continue; }
            await using var scope = scopeFactory.CreateAsyncScope();
            using var _ = scope.ServiceProvider.GetRequiredService<ITenantScope>()
                .BeginTenant(claimed.Value.TenantId, $"worker:{Environment.MachineName}");
            await scope.ServiceProvider.GetRequiredService<ISender>()
                .Send(new ProcessClaimedDocumentJobCommand(claimed.Value.JobId.Value), stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        catch (Exception ex) { LogWorkerLoopFailure(logger, ex); await Task.Delay(TimeSpan.FromSeconds(2), timeProvider, stoppingToken); }
    }
}
```
- Renew leases via `PeriodicTimer` every 20s and check `cancel_requested`. Isolate each `DocumentJobItem` in its own `try/catch` and **commit DB checkpoints per item** (`< 5 ms` tx) so mid-batch crashes preserve completed progress. Produce `Succeeded` / `PartiallySucceeded` with collision-proof `archive.zip` (`{itemIndex:D4}_{sanitizedRef}.{ext}`) + `manifest.json` / `Failed`. Retry `Transient` faults only (`2^attempt * 2s + jitter`, `MaxAttempts = 3`); fail `Terminal` `4xx` immediately; `POST :retry` clears `archive_storage_key`/`manifest_storage_key` and blocks archive downloads (`409`) until terminal completion.

---

## 6. Polly v8 Outbound Resilience, OpenTelemetry & Health Probes

| Dependency | Bulkhead (Conc / Queue) | Timeout (Attempt / Total) | Retry (Jittered Exp) | Circuit Breaker (50% ratio) |
|---|---|---|---|---|
| **Gotenberg** | `4` / `16` per pod | `15s` / `30s` | `2` (`500ms` base; **rewind spool stream first**) | `30s`, min `10` -> Break `15s` |
| **MinIO** | `16` / `32` per pod | `15s` / `30s` | `2` (`300ms` base; **rewind spool stream first**) | `30s`, min `20` -> Break `15s` |
| **Webhooks** | `8` / `32` per pod | `5s` / `10s` | `2` (`1s` base) + durable Outbox (`1m`, `5m`, `30m`) | Host break `60s` after `5` fails |
| **Tenant SQL** | `8` per tenant | `15s` command | `1` on socket reset only (never SQL errors) | Read-only + `<= 10,000` rows |
| **Redis** | Multiplexer pool | `500ms` | `0` (fast fallback per §3) | Managed by multiplexer |

- **OTel:** `ActivitySource("SmkDoc.Platform")` (W3C `traceparent`), `Meter("SmkDoc.Metrics")` (`smk.document.render.duration`, `smk.document.render.count`, `smk.queue.jobs.claimed`).
- **Probes:** `GET /health/live` = zero dependency checks (process liveness only); `GET /health/ready` = PostgreSQL, MinIO, Gotenberg, Redis (3s timeout).
