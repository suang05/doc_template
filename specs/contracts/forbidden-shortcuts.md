# Non-Lintable Behavioral Traps & Machine-Enforced Gate Index

<scope>
DocumentId: contract-forbidden-shortcuts
Role: Single canonical catalog of behavioral traps that compilers/linters CANNOT detect, plus the index of machine-enforced quality gates (zero prose duplication).
</scope>

---

## 1. Non-Lintable Behavioral Traps (LLM High-Risk Blind Spots)

| ID | Behavioral Trap | Mandatory Correct Behavior & Owning SSoT |
|---|---|---|
| `TRAP-01` | **Orphan MinIO Leak on Commit Failure** | Wrap post-upload `unitOfWork.CommitAsync(ct)` in `try/catch` calling best-effort `storagePort.DeleteAsync(..., CancellationToken.None)` before `throw;` (`playbooks/01`). |
| `TRAP-02` | **RLS Deadlock or Session Scope Leak** | Use transaction-local `set_config('app.current_tenant_id', @tid, true)` (`SET LOCAL`); run pre-tenant/claim queries (`api_keys`, `tenant_members`, `document_jobs`) exclusively via the 3 `SECURITY DEFINER` functions (`playbooks/02`). |
| `TRAP-03` | **L1 Cache Staleness on Auth/Tenant Revocation** | Always pass `HybridCacheEntryFlags.DisableLocalCache` for `smk:auth:key:*` and `smk:tenant:status:*`; use Redis Pub/Sub invalidation backplane for Tier B content caches (`playbooks/04`). |
| `TRAP-04` | **Idempotency Split-Brain or 24h Lockout** | Acquire with 60s `locked_until` reclaim lease in Tx1; persist `Completed` + `response_json` atomically inside Tx2 `IUnitOfWork.CommitAsync`; release `in_progress` with `CancellationToken.None` on pre-commit failure (`playbooks/02`). |
| `TRAP-05` | **Unrewound Stream on Polly Retry** | Reset seekable `HybridSpoolStream.Position = 0` before every Gotenberg/MinIO retry attempt (`playbooks/04`). |
| `TRAP-06` | **Webhook / SQL DNS Rebinding & Redirect SSRF** | Pin validated IPs via `SocketsHttpHandler.ConnectCallback` + `AllowAutoRedirect = false` on webhooks; pin IP + TLS hostname (`HostNameInCertificate` on SQL Server) + `Pooling = false` on external tenant SQL (`playbooks/04`). |
| `TRAP-07` | **SQL Server `SET TRANSACTION READ ONLY` Crash** | Never send `SET TRANSACTION READ ONLY` to SQL Server; use `ApplicationIntent=ReadOnly` + Read-Only AST guard + `db_datareader` login (`playbooks/04`). |
| `TRAP-08` | **Persistence in Pipeline B Preview** | Keep `POST /api/v1/documents/preview` 100% ephemeral: zero DB writes, zero MinIO uploads, zero `GenerationLog` rows (`playbooks/03`). |
| `TRAP-09` | **Aborting Whole Batch or Re-Running Succeeded Items** | Isolate each `DocumentJobItem` in its own `try/catch` (`PartiallySucceeded` + `manifest.json`); `POST :retry` re-queues strictly `Failed` items (`playbooks/04`, `contracts/domain-model-and-schema`). |
| `TRAP-10` | **Thai Tone-Mark Corruption & Remote Font Fetch** | Normalize strings via `.Normalize(NormalizationForm.FormC)` (`NFC`), keep `letter-spacing: normal`, and never link remote `fonts.googleapis.com` inside zero-egress Gotenberg templates (`playbooks/03`). |
| `TRAP-11` | **Disposing Egress Stream or Holding `JsonDocument`** | Never `await using` a stream returned to `Controller.File(stream, ...)`; never put `IDisposable` `JsonDocument` inside a Command record (use `ReadOnlyMemory<byte>`) (`playbooks/01`, `03`). |
| `TRAP-12` | **False DRY Across Vertical Slices** | Never share `Command`, `Request`, or `AbstractValidator<T>` via inheritance across distinct endpoints; share invariants strictly via Domain VOs and Aggregate methods (`playbooks/01`). |
| `TRAP-13` | **Unauthorized Libraries & Outdated API Hallucination** | Never introduce `AutoMapper`, `Serilog`, `NLog`, `FluentResults`, `ErrorOr`, `FluentAssertions` v8+, or legacy Polly v7 syntax (`Policy.Handle<>()`). Use C# 14 `extension(T)` mappings, `[LoggerMessage]`, typed exceptions, `xUnit Assert`, and `.NET 10` `.AddResilienceHandler(...)` (`playbooks/01`, `04`, `05`). |
| `TRAP-14` | **Broken-Window Legacy Mimicry & Parallel Shims** | Never copy retired `ProjectId`, `BreakGlassGrant`, `IUseCase`, or leave old filters/workers active alongside SSoT replacements (`AGENTS.md`, `specs/migration-state.md`). |
| `TRAP-15` | **Silent Gate Suppression** | Never add `#pragma warning disable`, `[Fact(Skip = "...")]`, allow-lists, or skip failing ArchTests/linters to fake a green build (`playbooks/05`). |

---

## 2. Machine-Enforced Gate Index (Zero Prose Duplication)

All deterministic syntax, API, security, and dependency rules live strictly in automated tooling:

| Enforcement Tool | Config / Source File | Rules Enforced Automatically |
|---|---|---|
| **Compiler & `.editorconfig`** | `backend-v2/Directory.Build.props`, `.editorconfig` | `net10.0`, C# 14, `Nullable`, `TreatWarningsAsErrors`, `CA1852` (`sealed`), `CA2000`, `CA2016` (`ct`), `CA1307`/`CA1309` (`Ordinal`), `SYSLIB1045` (`GeneratedRegex`). |
| **Banned APIs** | `backend-v2/BannedSymbols.txt` | Bans `DateTime.UtcNow/Now`, `Guid.NewGuid`, `new HttpClient()`, `MemoryStream.ToArray`, `File.ReadAllBytes*`, `Task.Result/Wait`, `Thread.Sleep`, `Channel.CreateUnbounded`, `IgnoreQueryFilters`, `FromSqlRaw`, `ExecuteSqlRaw*`, `System.Net.Dns`, `Database.EnsureCreated`, `Newtonsoft.Json`, `System.Drawing`, `DbSet.AddAsync`, `ControllerBase.Redirect`. |
| **Sonar & VSTHRD** | `Directory.Build.props` (`SonarAnalyzer.CSharp`, `VSTHRD`) | Cognitive Complexity `<= 15` (`S3776`), Params `<= 4` (`S107`), no empty catch (`S2486`), no `async void` (`VSTHRD100`), no sync-over-async (`VSTHRD002`/`103`), no unawaited tasks (`VSTHRD110`). |
| **Semgrep** | `.semgrep/smk-rules.yml` | No parallel `DbContext` in `Task.WhenAll`, no unbounded `Task.WhenAll(.Select)`, no empty catch / log-and-rethrow / `throw ex;`, XXE `DtdProcessing.Prohibit`, no raw HTML interpolation, no secret logging, no `localStorage` auth secrets. |
| **Architecture & OpenAPI** | `SmkDoc.Tests/Architecture/`, `Contracts/`, `npm run openapi:check` | 12-Rule layer/sealing/suffix/zero-`byte[]`/zero-`Api->Domain`/Controller-`ISender`/Query-no-WriteRepo/Policy firewall + RFC 9457 & Portal TS codegen parity. |
| **Specs Integrity** | `tools/ci/check-specs.ps1` (`npm run specs:check`) | Broken links (incl. `AGENTS.md` router), anti-monolith line ceilings, zero LaTeX math, zero ASCII box art, zero retired symbols. |
