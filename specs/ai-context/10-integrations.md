# 10 — External Service Integrations, SSRF IP-Pinning, Webhook Signing & Config Catalog

<context_scope>
DocumentId: 10-integrations
Role: Authoritative SSoT for external integration governance (Ports, Adapters & fail-fast Options), protocol contracts for Gotenberg 8 (Chromium & LibreOffice), MinIO S3 storage, Redis 7, External Tenant SQL databases (with DNS IP-pinning SSRF defense), HMAC-signed outgoing Webhooks, SMTP/API Email, and the canonical environment variable catalog.
PriorityOrder:
  1_UniversalStandard: Port/Adapter boundary law, Options startup validation, and the "Missing Secret -> Halt & Ask" security rule (Section 1).
  2_SystemAndToolingStandard: Protocol integration contracts for Gotenberg 8, MinIO S3, Redis 7, External Tenant SQL Drivers, Outgoing Webhooks, and Email (Section 2), plus the Environment Variable & Options Catalog (Section 3).
  3_DomainWorkflowApplication: DNS Rebinding IP-pinning flow, replay-protected Webhook HMAC-SHA256 signing format, and AI integration guardrails (Section 4).
DoNotDuplicateHere:
  - Options pattern & Outbound Streaming Adapter C# AST skeletons (Pattern I3 & I4) -> see `02-design-patterns.md`
  - Redis HybridCache key patterns & L1/L2 TTL matrix -> see `03-system-design.md` (Section 5.1)
  - Polly v8 bulkhead, timeout, retry & circuit breaker matrix -> see `04-error-handling.md` (Section 5)
  - MinIO object storage key path templates -> see `06-conventions.md` (Section 2.2)
</context_scope>

---

## 1. Integration Architecture Governance & Secret Safety

<integration_governance_and_secret_safety>
CoreIntegrationRules:
  1_StrictPortAndAdapterSeparation:
    Rule: "Every external backing service or third-party protocol is consumed strictly through an Application Port interface (`SmkDoc.Application/Common/Interfaces/` or `Features/{Module}/Abstractions/`) implemented by a `sealed` Adapter in `SmkDoc.Infrastructure/`. Third-party SDK types (`MinioClient`, `IConnectionMultiplexer`, `SmtpClient`, `HttpResponseMessage`) must NEVER leak outside `SmkDoc.Infrastructure`."
  2_FailFastOptionsOnStartup:
    Rule: "Every integration adapter binds its settings via a dedicated `sealed class {Subsystem}Options` registered with `.BindConfiguration(...).ValidateDataAnnotations().ValidateOnStart()` (`02-design-patterns.md` Pattern I4) so missing URLs, credentials, or invalid timeouts halt container startup immediately."
  3_MissingSecretHaltAndAskRule:
    RuntimeRule: "Production and staging containers must receive secrets exclusively through OS environment variables or mounted secret stores—never committed in `appsettings*.json`."
    AiAgentRule: "If an environment variable, encryption key ring, or external container is missing during development or testing, the AI agent MUST **HALT and ask the user** or point to `.env.example`—never hardcode fallback secrets in `src/` or disable `.ValidateOnStart()`."
</integration_governance_and_secret_safety>

---

## 2. External Service Integration Contracts (The 6 Backing Subsystems)

<external_services_contract_matrix>

### 2.1 Gotenberg 8 Render Microservice (`IPdfRenderer` / `GotenbergPdfRenderer`)
- **Network & Security Posture:** Runs on isolated internal network `gotenberg-net` (`--chromium-disable-javascript=true`, `--chromium-deny-private-ips=true`, zero external internet egress per `03-system-design.md §2.2`).
- **Dual Conversion Endpoints (`08-domain-glossary.md §2.4`):**
  1. **HTML-to-PDF (`POST /forms/chromium/convert/html`):**
     - Multipart form fields: `index.html` (UTF-8 NFC stream), optional `header.html` and `footer.html` (from `RenderProfile`), `paperWidth` / `paperHeight` (inches converted from `RenderProfile.PageSize`), `landscape` (`true`/`false`), `marginTop`/`marginBottom`/`marginLeft`/`marginRight`, `printBackground = true`, and `preferCssPageSize = true`.
     - Fonts: Uses pre-bundled container Google Fonts (`Sarabun`, `Noto Sans Thai`, `Noto Sans`) by default; tenant custom `Font` files are streamed as multipart file attachments (cached locally on worker/API `/tmp/smk-font-cache/{sha256Hex}` so MinIO is not re-queried on every render).
  2. **Office-to-PDF (`POST /forms/libreoffice/convert`):**
     - Accepts the data-bound `.docx` (from `DocxRenderEngine`) or `.xlsx` (from `XlsxRenderEngine`) `HybridSpoolStream` as multipart file `document.docx` / `document.xlsx` (with `landscape` flag when configured in `RenderProfile`) and streams back the converted PDF.
- **Stream & Retry Contract:** Always dispatch with `HttpCompletionOption.ResponseHeadersRead`, wrap returned streams in `ResponseDisposingStream` (`02-design-patterns.md` Pattern I3), and rewind input `HybridSpoolStream.Position = 0` on Polly v8 retry (`04-error-handling.md §5`).

### 2.2 MinIO S3 Object Storage (`IStoragePort` / `MinioStorageAdapter`)
- **Object Key Standard:** Strictly follow the 4 canonical key templates (`tenants/{tenantId}/...`) defined in `06-conventions.md` Section 2.2.
- **Streaming & Integrity Rules:**
  - Upload (`PutObjectArgs`) and download (`GetObjectArgs`) operate exclusively over `Stream` (`HybridSpoolStream` or destination pipe) with custom metadata `x-amz-meta-sha256` storing the pre-computed `Sha256Hex`.
  - **Gateway Streaming Egress (No Internal Presigned URL Leaks):** Because MinIO runs inside the private `backend-net` network (`http://minio:9000`), API endpoints (`GET /api/v1/documents/{id}/download`, `GET /api/v1/document-jobs/{id}/archive`) stream bytes directly from `IStoragePort.OpenReadAsync(...)` through `SmkDoc.Api` (`FileStreamResult` with `X-Content-SHA256`) after verifying tenant RBAC—never return unreachable internal `minio:9000` presigned URLs to M2M callers.

### 2.3 Redis 7 Cache, Rate Limiter & `StagedTemplate` Store
- **Multiplexer Configuration:** Configure `StackExchange.Redis` with `AbortOnConnectFail = false`, `ConnectTimeout = 1000`, `SyncTimeout = 500`, and `AsyncTimeout = 500`.
- **Three Isolated Responsibilities (`03-system-design.md §5.1`):**
  1. **L2 Backing Store for `.NET 10 HybridCache`:** Used by infrastructure caching decorators (`CachedPublishedTemplateReader`, `CachedTenantStatusReader`, `CachedDatasetExecutionAdapter`) with stampede protection and **Fail-Open fallback** to PostgreSQL on `RedisException`.
  2. **Ephemeral `StagedTemplateStore` (`smk:staged:{tenantId}:{stagedId}`):** Stores staged upload metadata + temporary MinIO pointer with a 30-minute sliding TTL (**Fail-Fast `503`** if Redis is down during portal authoring upload).
  3. **Distributed Rate Limiter (`smk:rl:{policy}:{partitionKey}`):** Atomic Lua sliding-window counter (**Fail-Open with Warning log** on Redis outage).

### 2.4 External Tenant SQL Databases (`IDatasetExecutionPort` & SSRF IP-Pinning Protocol)
- **Supported Providers (`ISqlDriverStrategy`):** `PostgreSql` (`Npgsql`), `MySql` (`MySqlConnector`), and `SqlServer` (`Microsoft.Data.SqlClient`).
- **Mandatory 5-Step Execution & SSRF Defense-in-Depth Protocol:**
  1. **Key-Versioned Decryption:** Decrypt `DataConnection.EncryptedConnectionString` (`v{keyId}:{nonce}:{cipher}:{tag}`) using the matching `keyId` from `EncryptionOptions.KeyRing`.
  2. **DNS Resolution & Egress CIDR Validation (`IConnectionHostValidator`):** Resolve the target DB hostname via `Dns.GetHostAddressesAsync(host, ct)`. Normalize IPv4-mapped IPv6 addresses (`::ffff:x.x.x.x` $\rightarrow$ IPv4) and verify **every** resolved IP against:
     - **Platform Deny-List (Always Blocked):** Loopback (`127.0.0.0/8`, `::1`), Link-Local & Cloud Metadata (`169.254.0.0/16`, `fe80::/10`), Multicast/Broadcast, and internal Docker network subnets.
     - **Tenant Allow-List:** Private RFC 1918 ranges (`10.0.0.0/8`, `172.16.0.0/12`, `192.168.0.0/16`) are blocked by default unless the target IP falls within an explicit CIDR configured in `Tenant.AllowedEgressCidrs`. Any violation throws `SecurityViolationException` (`403 EGRESS_DENIED` with coarsened wire detail per `04-error-handling.md §2`).
  3. **IP Pinning (Defeating DNS Rebinding TOCTOU):** Replace the hostname in the driver connection string with the **first validated IP address** while setting the driver's TLS certificate hostname property (`Host` / `ServerName`) to the original DNS name so the driver never performs a second unvalidated DNS lookup.
  4. **Provider-Specific Read-Only Session & Pooling Isolation (`ISqlDriverStrategy`):** Set `Pooling = false` on external tenant connections (prevents credential/socket persistence across disparate external servers), open connection with `ConnectTimeout = 5s`, and enforce read-only execution per database engine before running the parameterized Dapper `CommandDefinition(sql, parameters, commandTimeout: 15, cancellationToken: ct)`:
     - **PostgreSQL (`Npgsql`) & MySQL (`MySqlConnector`):** Open a transaction (`BeginTransactionAsync`) and execute `SET TRANSACTION READ ONLY;`.
     - **SQL Server (`Microsoft.Data.SqlClient`):** Because T-SQL does not support `SET TRANSACTION READ ONLY`, enforce a 3-layer guard: (a) set `ApplicationIntent = ApplicationIntent.ReadOnly` in `SqlConnectionStringBuilder`, (b) validate the query through a **Read-Only SQL AST/Keyword Guard** (must start with `SELECT` or `WITH` CTE; reject multi-statement `;` and all DML/DDL/EXEC keywords `INSERT`, `UPDATE`, `DELETE`, `MERGE`, `INTO`, `EXEC`, `EXECUTE`, `CREATE`, `ALTER`, `DROP`, `TRUNCATE`, `GRANT`), and (c) execute inside a `SqlTransaction` that unconditionally calls `await transaction.RollbackAsync(ct)` in the `finally` block.
  5. **Bounded Row Streaming:** Stream up to `10,000` rows maximum into a `JsonDocument`; if the query exceeds `10,000` rows, abort reading and throw `DomainValidationException` (`422 DATASET_ROW_LIMIT_EXCEEDED`).

### 2.5 Outgoing M2M Webhooks (`IWebhookDispatcher` / `HttpWebhookDispatcher`)
- **Configuration Source:** Reads `Tenant.WebhookConfig` (`tenants.webhook_config` JSONB: `CallbackUrl`, `EncryptedHmacSecret`, `IsEnabled` per `08-domain-glossary.md §1.1`). If `IsEnabled == false` or `CallbackUrl` is null, skip dispatch cleanly.
- **SSRF & DNS Rebinding IP-Pinning (`SocketsHttpHandler.ConnectCallback`):** Configure the `HttpWebhookDispatcher` typed `HttpClient` with a custom `SocketsHttpHandler.ConnectCallback` that invokes `IConnectionHostValidator.ResolveAndValidateIpAsync(context.DnsEndPoint.Host, ct)` (requiring `https://` in production and blocking all denied/private CIDRs) and connects the TCP `Socket` directly to the validated `IPAddress`. This eliminates DNS Rebinding TOCTOU while keeping the original hostname intact for TLS SNI and the HTTP `Host` header.
- **Replay-Protected HMAC-SHA256 Signature Contract:**
  - Compute `string signedPayload = $"{unixTimestampSeconds}.{rawJsonBody}";`
  - Compute `hmacHex = Convert.ToHexStringLower(HMACSHA256.HashData(utf8Secret, Encoding.UTF8.GetBytes(signedPayload)));`
  - Emit standard headers on every webhook `POST`:
    - `Content-Type: application/json; charset=utf-8`
    - `X-SmkDoc-Event: document_job.completed` (or `document_job.failed`)
    - `X-SmkDoc-Delivery-Id: {outboxMessageId}`
    - `X-SmkDoc-Signature: t={unixTimestampSeconds},v1={hmacHex}`
- **Retry & Circuit Breaker:** Governed by the `IWebhookDispatcher` Polly v8 policy + Outbox durable retry schedule (`1m`, `5m`, `30m`) defined in `04-error-handling.md` Section 5.

### 2.6 Outbound Transactional Email (`IEmailSender` / `SmtpEmailSender`)
- **Scope:** Triggered strictly via Outbox notification handlers (`INotificationHandler<TDomainEvent>`) for portal user invitations, password resets, and optional batch completion notifications.
- **Safety:** Uses async TLS-enforced SMTP (or configured HTTP Email API adapter) with a 10-second timeout; never called synchronously inside an API request thread.
</external_services_contract_matrix>

---

## 3. Canonical Configuration & Environment Variable Catalog (`.env.example` SSoT)

<configuration_and_env_catalog>
# Every IOptions<T> class maps 1:1 to a configuration section overridden by OS environment variables using double-underscore (__) separators.

| `IOptions<T>` Class | Config Section | Mandatory Environment Variables (`.env.example`) | Secret? | Default / Validation Constraint |
|---|---|---|---|---|
| **`PostgresOptions`** | `ConnectionStrings` | `ConnectionStrings__DefaultConnection` | **Yes** | Required; must connect as `smk_app` (`NOSUPERUSER NOBYPASSRLS`). |
| **`RedisOptions`** | `Redis` | `Redis__ConnectionString`<br>`Redis__InstanceName` | **Yes** | Required; `InstanceName` defaults to `"smk:"`. |
| **`MinioOptions`** | `Minio` | `Minio__Endpoint`<br>`Minio__AccessKey`<br>`Minio__SecretKey`<br>`Minio__BucketName`<br>`Minio__UseSsl` | **Yes** | All required; `BucketName` defaults to `"smk-artifacts"`. |
| **`GotenbergOptions`** | `Gotenberg` | `Gotenberg__BaseUrl`<br>`Gotenberg__MaxConcurrentRenders`<br>`Gotenberg__TimeoutSeconds` | No | `[Url]` required; `MaxConcurrentRenders` `1..32` (default `4`); `TimeoutSeconds` `5..120` (default `30`). |
| **`EncryptionOptions`** | `Security:Encryption` | `Security__Encryption__ActiveKeyId`<br>`Security__Encryption__KeyRing__v1` | **Yes** | Required; each key in `KeyRing` must be a 256-bit (32-byte Base64) AES-GCM key. |
| **`AuthOptions`** | `Security:Auth` | `Security__Auth__ApiKeyHmacPepper`<br>`Security__Auth__JwtSigningKey`<br>`Security__Auth__JwtIssuer`<br>`Security__Auth__JwtAudience` | **Yes** | Required; `ApiKeyHmacPepper` and `JwtSigningKey` must be $\ge 32$ cryptographically random bytes (Base64). |
| **`EgressPolicyOptions`** | `Security:Egress` | `Security__Egress__AllowPrivateNetworkInDev`<br>`Security__Egress__MaxDatasetRows` | No | `AllowPrivateNetworkInDev` defaults to `false` in Production; `MaxDatasetRows` clamped `1..10000` (default `10000`). |
| **`SmtpOptions`** | `Notifications:Smtp` | `Notifications__Smtp__Host`<br>`Notifications__Smtp__Port`<br>`Notifications__Smtp__Username`<br>`Notifications__Smtp__Password`<br>`Notifications__Smtp__FromAddress` | **Yes** | Required when `Notifications__Smtp__Enabled=true`. |
| **`WorkerOptions`** | `Worker` | `Worker__EnabledRoles`<br>`Worker__MaxConcurrentJobs`<br>`Worker__LeaseDurationSeconds` | No | `EnabledRoles`: `BatchJobProcessor,OutboxRelay,RetentionCleanup`; `LeaseDurationSeconds` default `60`. |
</configuration_and_env_catalog>

---

## 4. AI Integration & External Adapter Guardrails

<ai_integration_guardrails>
# Explicit guardrails reinforcing Sections 1–3 against common LLM external integration and security defects.

Trap1_DnsRebindingUnpinnedExternalConnection:
  Symptom: "Validating a `DataConnection` hostname with `Dns.GetHostAddressesAsync` and then passing the original unpinned hostname string to `new NpgsqlConnection(connStr)`."
  WhyBad: "Vulnerable to DNS Rebinding (TOCTOU): an attacker's DNS server can return a public IP during validation and `127.0.0.1` / `169.254.169.254` a millisecond later when the SQL driver connects (violates Section 2.4 Step 3)."
  Guardrail: "Always replace the connection string host with the validated IP address from `IConnectionHostValidator` while preserving the original hostname in the TLS `Host`/`ServerName` verification parameter."

Trap2_LeakingInternalMinioPresignedUrlsToExternalCallers:
  Symptom: "Calling `minioClient.PresignedGetObjectAsync()` on an internal `http://minio:9000` endpoint and returning that URL in `GenerateDocumentDto`."
  WhyBad: "External M2M callers and browsers outside the internal `backend-net` Docker network cannot resolve `minio:9000`, breaking all document downloads (violates Section 2.2)."
  Guardrail: "Return the platform gateway download route (`/api/v1/documents/{id}/download` or `/api/v1/document-jobs/{id}/archive`) and stream the object through `SmkDoc.Api` using `FileStreamResult`."

Trap3_ConnectionPoolExhaustionOnExternalTenantDatabases:
  Symptom: "Leaving default `Pooling=true` on dynamic tenant `DataConnection` connection strings."
  WhyBad: "Creates dozens of idle connection pools in `SmkDoc.Api` / `SmkDoc.Worker` across hundreds of external tenant databases and retains stale credentials after a tenant rotates their password (violates Section 2.4 Step 4)."
  Guardrail: "Enforce `Pooling = false` on external tenant database connections and rely on Redis `HybridCache` (`Dataset.CacheTtlSeconds`) to cache repeated dataset results."

Trap4_UnsignedOrReplayableOutgoingWebhooks:
  Symptom: "Sending webhook `POST` requests without `X-SmkDoc-Signature`, or hashing only the JSON body without binding the Unix timestamp `t={timestamp}`."
  WhyBad: "Allows attackers to forge fake job completion callbacks or replay captured webhook payloads indefinitely (violates Section 2.5)."
  Guardrail: "Sign `{unixTimestampSeconds}.{rawJsonBody}` using HMAC-SHA256 with the tenant's decrypted `WebhookConfig.EncryptedHmacSecret` and emit `X-SmkDoc-Signature: t={timestamp},v1={hmacHex}`."

Trap5_ReDownloadingCustomFontsFromMinioOnEveryRender:
  Symptom: "Fetching tenant `Font` binaries from MinIO on every single document render request without local disk caching."
  WhyBad: "Adds unnecessary S3 network latency and bandwidth overhead on high-volume batch rendering (violates Section 2.1)."
  Guardrail: "Cache downloaded font files in the container's local temp directory keyed by their immutable `Sha256Hex` (`/tmp/smk-font-cache/{sha256Hex}.{ext}`)."

Trap6_HardcodingFallbackSecretsInOptionsOrAppsettings:
  Symptom: "Setting default secret strings like `public string JwtSigningKey { get; init; } = \"super-secret-default-key-12345\";` in an `*Options` class or `appsettings.json`."
  WhyBad: "Risks deploying a known hardcoded secret to production if an environment variable is accidentally omitted (violates Section 1 `3_MissingSecretHaltAndAskRule`)."
  Guardrail: "Initialize secret properties to `string.Empty` with `[Required, MinLength(32)]` and enforce `.ValidateOnStart()` so missing secrets fail container boot immediately."
</ai_integration_guardrails>
