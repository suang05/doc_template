# Active Migration Bridge — As-Is (`backend-v2`) -> To-Be SSoT

<scope>
DocumentId: migration-state
Role: Temporary As-Is vs To-Be reality lock preventing LLM split-brain during Phase 3 modular refactoring. Delete this file once all 6 tracks reach `[SSOT_ACTIVE]`.
</scope>

---

## 1. Module & Subsystem Migration Tracker

Rule: Never mix legacy (`ProjectId`, `IUseCase`, `Handlebars`) and SSoT (`TenantId`, `MediatR`, `Scriban`) inside the same module slice. Migrate 1 track end-to-end (code + tests + delete legacy shims) before advancing.

| Track | Scope | Status | Current As-Is Reality in `backend-v2/` | Target SSoT Cutover Actions (Phase 3) |
|---|---|---|---|---|
| **T1: Foundation Kernel** | `Domain/Common`, `Application/Common`, `Persistence`, `Api/Middleware`, `ArchTests` | `[LEGACY_FROZEN]` | `BaseEntity`, `IMustHaveProject`, `ICurrentProjectContext`, `IUseCase<,>`, `ValidatingUseCaseDecorator`, `CleanArchitectureTests` enforcing `IUseCase` & `IMustHaveProject`. | Add `MediatR`, `HybridCache`, `Respawn`, `PdfPig`; introduce `ITenantContext`/`ITenantScope`, 4-stage MediatR behaviors, `ETagResponseFilter`, `TenantRlsTransactionInterceptor`, 3 `SECURITY DEFINER` SQL functions, and 12-Rule `ArchitectureFirewallTests`. |
| **T2: Config & Docker Cutover** | `IOptions<T>`, `.env.example`, `docker-compose.v2.yml`, Health Probes | `[LEGACY_FROZEN]` | Code reads `Jwt:Secret`, `EncryptionKey`, `Security:ApiKeyPepper`, `GotenbergUrl`, `ConnectionStrings:Redis`, `/health`. | Switch C# `*Options` (`ValidateOnStart`) + `docker-compose.v2.yml` + `.env.example` atomically to `contracts/config-and-env.md` (`Security__Auth__*`, `Security__Encryption__KeyRing__v1`, `Gotenberg__BaseUrl`, `Redis__ConnectionString`, `/health/live` & `/health/ready`). |
| **T3: Tenancy & Identity** | `Tenancy/`, `Identity/` | `[LEGACY_FROZEN]` | `Company`, `Project`, `ProjectId`, `Project-Id` header, `BreakGlassGrant`, `UserProjectRole`, no `refresh_tokens` table. | Collapse to Single-Level `Tenant` (`Tenant-Id`), audited `SuperAdmin`, `TenantMember`, `refresh_tokens` family rotation/reuse detection, Tier A `DisableLocalCache` auth cache; delete `BreakGlassGrant` & `Company`/`Project`. |
| **T4: Authoring & Integration** | `Authoring/`, `Integration/` | `[LEGACY_FROZEN]` | `TemplateDraft`, `FieldMapping`, `DataBinding` separate module, `Application/Modules/*`. | Move to `Features/{Authoring,Integration}/`, scalar `PublishedVersionNumber`, Redis-only `StagedTemplate`, `RenderProfile` JSONB, `SqlServer` `HostNameInCertificate`/`db_datareader`, `Pooling=false`. |
| **T5: Rendering & Worker** | `Rendering/`, `SmkDoc.Worker/` | `[LEGACY_FROZEN]` | `Handlebars.Net`, `SkiaSharp` barcode binding, `SmkDoc.Worker` only has `Program.cs`, no 16 KB audit cutoff or `locked_until` idempotency lease. | Swap to `Scriban` + LibreOffice two-stage PDF, `HybridSpoolStream` compensating delete, `generation_logs` 16 KB cutoff, atomic Tx2 idempotency + `locked_until`, resilient `DocumentJobWorker` + `PartiallySucceeded` manifest + `ConnectCallback` webhook IP-pinning. |
| **T6: Support Portal (`frontend-v2`)** | Next.js 15 App Router BFF & Studio | `[LEGACY_FROZEN]` | Uses `Project-Id` proxy header & old `openapi.json` schema. | Regenerate `specs/openapi.json` + `src/lib/api/schema.d.ts`; switch `/api/proxy` to `Tenant-Id` + silent `401` refresh + selective `If-Match` parity (`playbooks/06`). |

---

## 2. Package Baseline Cutover (`backend-v2/Directory.Packages.props`)

| Action | NuGet Package | Target Track | Rationale |
|---|---|---|---|
| **Add** | `MediatR` | T1 | ADR-0002 CQRS `ISender` & 4-stage `IPipelineBehavior`. |
| **Add** | `Microsoft.Extensions.Caching.Hybrid` | T1 / T3 | ADR-0004 Risk-tiered L1+L2 Redis `HybridCache`. |
| **Add** | `Respawn`, `UglyToad.PdfPig` | T1 / T5 | Playbook 05 fast PG 17 Testcontainers reset & managed PDF verification. |
| **Add** | `MySqlConnector`, `Microsoft.Data.SqlClient` | T4 | Playbook 04 `ISqlDriverStrategy` for MySQL & SQL Server (`HostNameInCertificate`). |
| **Add** | `OpenTelemetry.Extensions.Hosting`, `OpenTelemetry.Instrumentation.AspNetCore` | T1 | Playbook 04 W3C `traceparent`, `SmkDoc.Platform` / `SmkDoc.Metrics`. |
| **Swap** | `Handlebars.Net` -> `Scriban` | T5 | ADR-0005 sandboxed `LoopLimit` / `RecursiveLimit` + universal filters. |
| **Remove** | `SkiaSharp*`, `ZXing.Net.Bindings.SkiaSharp` (replace with pure `ZXing.Net` SVG) | T5 | Playbook 03 zero native graphics dependency on Linux containers. |
| **Retire** | `FluentAssertions` (migrate to `xUnit Assert.*`) | T1–T5 | Playbook 05 single assertion library; eliminates v8+ commercial license risk. |
