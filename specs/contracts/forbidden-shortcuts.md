# Non-Lintable Behavioral Traps & Machine-Enforced Gate Index

<scope>
DocumentId: contract-forbidden-shortcuts
Role: Single canonical catalog of behavioral traps that compilers/linters CANNOT detect, plus the index of machine-enforced quality gates (zero prose duplication).
</scope>

---

## 1. Non-Lintable Behavioral Traps (LLM High-Risk Blind Spots)

| ID | Behavioral Trap | Mandatory Correct Behavior & Owning SSoT |
|---|---|---|
| `TRAP-01` | **Uploading Unscanned Files or Orphan MinIO Leak** | Validate format, spool via `HybridSpoolStream` (computing `Sha256Hex`), and run `ITemplateSecurityScanner` BEFORE uploading to MinIO; wrap post-upload `unitOfWork.CommitAsync(ct)` in `try/catch` calling compensating `DeleteAsync(..., CancellationToken.None)` (`playbooks/01`). |
| `TRAP-02` | **RLS Deadlock or Session Scope Leak** | Use transaction-local `set_config('app.current_tenant_id', @tid, true)` (`SET LOCAL`); run pre-tenant/claim queries (`api_keys`, `tenant_members`, `document_jobs`) exclusively via the 3 `SECURITY DEFINER` functions (`playbooks/02`). |
| `TRAP-03` | **L1 Cache Staleness on Auth/Tenant Revocation** | Pass `HybridCacheEntryFlags.DisableLocalCache` for Tier A keys (`smk:auth:key:*`, `smk:tenant:status:*`); use `FusionCache` (MIT) + Redis Backplane for Tier B cross-pod L1 eviction (`playbooks/04`). |
| `TRAP-04` | **Idempotency Split-Brain or Fingerprint Overwrite** | Reclaim expired `in_progress` lease ONLY when `payload_fingerprint = EXCLUDED.payload_fingerprint` (never overwrite fingerprint); commit `Completed` + `response_json` inside Tx2 `IUnitOfWork.CommitAsync`; release lock with `CancellationToken.None` on pre-commit failure (`playbooks/02`). |
| `TRAP-05` | **Concurrent `401` Self-Revoking Refresh Family** | Serialize Portal BFF token refreshes via Single-Flight Refresh Lock per session/family so parallel `401` calls never replay a rotated refresh token and trigger reuse revocation (`playbooks/06`). |
| `TRAP-06` | **Unrewound Stream on Polly Retry** | Reset seekable `HybridSpoolStream.Position = 0` before every Gotenberg/MinIO retry attempt (`playbooks/04`). |
| `TRAP-07` | **Webhook / SQL DNS Rebinding & Redirect SSRF** | Pin validated IPs via `SocketsHttpHandler.ConnectCallback` + `AllowAutoRedirect = false` on webhooks; pin IP + TLS hostname (`HostNameInCertificate` on SQL Server) + `Pooling = false` on external tenant SQL (`playbooks/04`). |
| `TRAP-08` | **SQL Server `SET TRANSACTION READ ONLY` Crash** | Never send `SET TRANSACTION READ ONLY` to SQL Server; use `ApplicationIntent=ReadOnly` + Read-Only AST guard + `db_datareader` login (`playbooks/04`). |
| `TRAP-09` | **Persistence in Pipeline B Preview** | Keep `POST /api/v1/documents/preview` 100% ephemeral: zero DB writes, zero MinIO uploads, zero `GenerationLog` rows (`playbooks/03`). |
| `TRAP-10` | **Aborting Whole Batch or Re-Running Succeeded Items** | Isolate each `DocumentJobItem` in its own `try/catch` (`PartiallySucceeded` + `manifest.json`); `POST :retry` re-queues strictly `Failed` items (`playbooks/04`, `contracts/domain-model-and-schema`). |
| `TRAP-11` | **Thai Tone-Mark Corruption & Remote Font Fetch** | Normalize strings via `.Normalize(NormalizationForm.FormC)` (`NFC`), keep `letter-spacing: normal`, and never link remote `fonts.googleapis.com` inside zero-egress Gotenberg templates (`playbooks/03`). |
| `TRAP-12` | **Disposing Egress Stream or Holding `JsonDocument`** | Never `await using` a stream returned to `Controller.File(stream, ...)`; never put `IDisposable` `JsonDocument` inside a Command record (use `ReadOnlyMemory<byte>`) (`playbooks/01`, `03`). |
| `TRAP-13` | **False DRY Across Vertical Slices** | Never share `Command`, `Request`, or `AbstractValidator<T>` via inheritance across distinct endpoints; share invariants strictly via Domain VOs and Aggregate methods (`playbooks/01`). |
| `TRAP-14` | **Commercial License Traps & Outdated API Hallucination** | Pin `MediatR` `12.4.1` (Apache-2.0; ban `>= 13.0` commercial). Never introduce `FluentAssertions >= 8.0`, `EPPlus >= 5.0`, `iText7`, `AutoMapper`, `Serilog`, `NLog`, `FluentResults`, `ErrorOr`, or Polly v7 (`Policy.Handle<>()`). Use C# 14 `extension(T)`, `[LoggerMessage]`, typed exceptions, `xUnit Assert`, and `.AddResilienceHandler(...)` (`playbooks/01`, `04`, `05`). |
| `TRAP-15` | **Broken-Window Legacy Mimicry & Silent Gate Suppression** | Never copy retired `ProjectId`, `BreakGlassGrant`, `IUseCase`, leave legacy shims alive, or add `#pragma warning disable` / `[Fact(Skip)]` / ArchTest allow-lists (`AGENTS.md`, `playbooks/05`). |

---

## 2. Machine-Enforced Gate Index (Zero Prose Duplication)

All deterministic syntax, API, security, and dependency rules live strictly in automated tooling:

| Enforcement Tool | Config / Source File | Rules Enforced Automatically |
|---|---|---|
| **Compiler & `.editorconfig`** | `backend-v2/Directory.Build.props`, `.editorconfig` | `net10.0`, C# 14, `Nullable`, `TreatWarningsAsErrors`, `CA1852` (`sealed`), `CA2000`, `CA2016` (`ct`), `CA1307`/`CA1309` (`Ordinal`), `SYSLIB1045` (`GeneratedRegex`). |
| **Banned APIs** | `backend-v2/BannedSymbols.txt` | Bans `DateTime.UtcNow/Now`, `Guid.NewGuid`, `new HttpClient()`, `MemoryStream.ToArray`, `File.ReadAllBytes*`, `Task.Result/Wait`, `Thread.Sleep`, `Channel.CreateUnbounded`, `IgnoreQueryFilters`, `FromSqlRaw`, `ExecuteSqlRaw*`, `System.Net.Dns`, `Database.EnsureCreated`, `Newtonsoft.Json`, `System.Drawing`, `DbSet.AddAsync`, `ControllerBase.Redirect`. |
| **Sonar & VSTHRD** | `Directory.Build.props` (`SonarAnalyzer.CSharp`, `VSTHRD`) | Cognitive Complexity `<= 15` (`S3776`), Constructor/Method Params `<= 5` (`S107` configured to `5`; regular methods `<= 4` by convention, data `record`s group optional fields), no empty catch (`S2486`), no `async void` (`VSTHRD100`), no sync-over-async (`VSTHRD002`/`103`), no unawaited tasks (`VSTHRD110`). |
| **Semgrep** | `.semgrep/smk-rules.yml` | No parallel `DbContext` in `Task.WhenAll`, no unbounded `Task.WhenAll(.Select)`, no empty catch / log-and-rethrow / `throw ex;`, XXE `DtdProcessing.Prohibit`, no raw HTML interpolation, no secret logging, no `localStorage` auth secrets. |
| **Architecture & OpenAPI** | `SmkDoc.Tests/Architecture/`, `Contracts/`, `npm run openapi:check` | 18-Rule layer/sealing/suffix/zero-`byte[]`/zero-`Api->Domain`/Controller-`ISender`/Query-no-WriteRepo/Policy/CacheKeys-SSoT/FORCE-RLS-guard/OpenAPI-binary-idempotency firewall + RFC 9457 & Portal TS codegen parity. |
| **Specs Integrity** | `tools/ci/check-specs.ps1` (`npm run specs:check`) | Broken links (incl. `AGENTS.md` router & backtick `§N.M` section refs), anti-monolith ceilings, zero LaTeX math, zero ASCII box art, zero retired symbols. |
