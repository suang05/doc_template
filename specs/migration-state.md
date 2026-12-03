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
| **T1: Foundation Kernel** | `Domain/Common`, `Application/Common`, `Persistence`, `Api/Middleware`, `ArchTests` | `[SSOT_ACTIVE]` | Verified on `net10.0`: 0 warnings/0 errors, 51/51 Unit & 12-Rule ArchTests (zero allow-lists), 6/6 PG 17 `smk_app` Testcontainers RLS & Idempotency tests, 0 CVEs. | Completed (`InitialFoundationKernel` migration, `SmkDoc.Migrator`, `AutoTransactionBehavior.Always`, `ExceptionClassifier`, `ETagResponseFilter`, `IfMatchVersionModelBinder`). |
| **T2: Config, Seeder & Docker** | `IOptions<T>`, `SmkDoc.Migrator`, `.env.example`, `docker-compose.v2.yml`, Health Probes | `[SSOT_ACTIVE]` | Verified on `net10.0`: 10 `*Options` (`ValidateOnStart`), zero hardcoded secrets in `appsettings.json`, `FusionCache 2.10` `.AsHybridCache()` + Redis Backplane, OTel, `/health/live` & `/health/ready`, `doc-migrator-v2` isolated Compose service. | Completed (60/60 Unit & 12-Rule ArchTests, 9/9 live PG 17 + Redis 7 Backplane/Outage Testcontainers, `docker compose config -q` = Exit 0). |
| **T3: Tenancy & Identity** | `Tenancy/`, `Identity/` | `[SSOT_ACTIVE]` | Verified on `net10.0`: Single-Level `Tenant` (`Tenant-Id`), audited `SuperAdmin`, `TenantMember` & `ApiKey` (`FORCE RLS`), `fn_resolve_api_key_by_prefix` & `fn_list_user_memberships` (`SECURITY DEFINER`), `refresh_tokens` family rotation & reuse detection, key-versioned AES-256-GCM (`v{keyId}:...`), Tier A `DisableLocalCache`, `SmkDoc.Migrator --seed-admin` (BCrypt cost 12), all 23 Tenancy/Identity/Auth API actions. | Completed (`AddTenancyAndIdentity` migration, 99/99 Unit & 12-Rule ArchTests zero allow-lists, 14/14 live PG 17 `smk_app` + Redis 7 tests, `redocly lint specs/openapi.json` = 0 errors / 0 warnings). |
| **T4: Authoring & Integration** | `Authoring/`, `Integration/` | `[SSOT_ACTIVE]` | Verified on `net10.0`: `Template`/`TemplateVersion` (scalar `PublishedVersionNumber`, Zero-Circular-FK), shared `Domain/Common/Sha256Hash`, Tier 1 `JsonObjectValidation` on schemas, `ITemplateAuthoringPolicy` (Zone 2 `ITenantQuotaReader` & `IDatasetAliasLookup`), cohesive `ITemplateAssetIngestor` (`UtcNow` via `TimeProvider`) + `HybridSpoolStream` + `MinioStorageAdapter` (fail-fast `MinioOptions` + `503` on `ExistsAsync`), Zip-Bomb/XXE & whole-part/worksheet Scriban/OpenXML/ClosedXML AST scan (cross-paragraph/cross-cell `for` loops), Draft 2020-12 `JsonSchema.Net` + recursive `JsonSchemaPathMatcher` (`$ref`/`$defs`/`allOf`/`oneOf`/`anyOf`/`items`), Redis-only 30m `StagedTemplate` (Fail-Fast `503`), `404` anti-enumeration on `ListVersionsAsync`, `Font` + `LocalFontCache`, `DataConnection` (syntax-validated AES-256-GCM + provider-change credential guard + inactive kill-switch) + `Dataset`, `ConnectionHostValidator` SSRF IP-pinning + hardened `SqlReadOnlyAstGuard` + PG/MySQL/SQL Server `ISqlDriverStrategy` (full TLS hostname pinning on all 3 engines + SQL Server `IntegratedSecurity=false` & strict `db_datareader`-only check), 30 thin API actions + least-privilege RBAC (`CanManageDatasets` on all `/datasets/**`, `CanManageTemplates` on all `/fonts/**`) + selective `If-Match` + `[RateLimitPolicy]` (`tenant:{id}:ip:{ip}` BFF partition). | Completed (`AddAuthoringAndIntegration` migration with `FORCE RLS` on 5 tables, 190/190 Unit & 15-Rule ArchTests zero allow-lists incl. Repository isolation, 1-Type-Per-File/300-LOC, Canonical-Infra & Handler `Handle()` `<= 40 LOC`, 29/29 live PG 17 `smk_app` + Redis 7 tests, `redocly lint specs/openapi.json` = 0 errors / 0 warnings). |
| **T5: Rendering & Worker** | `Rendering/`, `SmkDoc.Worker/` | `[LEGACY_FROZEN]` | `Handlebars.Net`, `SkiaSharp` barcode binding, `SmkDoc.Worker` only has `Program.cs`, no 16 KB audit cutoff or `locked_until` idempotency lease. | Swap to `Scriban` + LibreOffice two-stage PDF, `HybridSpoolStream` scan-before-upload + compensating delete, `generation_logs` 16 KB cutoff, fingerprint-safe atomic Tx2 idempotency + `locked_until`, resilient `DocumentJobWorker` + `PartiallySucceeded` manifest + `ConnectCallback` webhook IP-pinning. |
| **T6: Support Portal (`frontend-v2`)** | Next.js 15 App Router BFF & Studio | `[LEGACY_FROZEN]` | Uses `Project-Id` proxy header & old `openapi.json` schema. | Regenerate `specs/openapi.json` + `src/lib/api/schema.d.ts`; switch `/api/proxy/v1/*` -> `${API_INTERNAL_URL}/api/v1/*` with `Tenant-Id` + Single-Flight silent `401` refresh + selective `If-Match` + Tenant Switcher + Job Console (`playbooks/06`). |

---

## 2. Package Baseline Cutover (`backend-v2/Directory.Packages.props`)

| Action | NuGet Package & License Pin | Target Track | Rationale |
|---|---|---|---|
| **Add (Pinned)** | `MediatR` **`12.4.1`** (**Apache-2.0**; **`>= 13.0` commercial BANNED**) | T1 | ADR-0002 CQRS `ISender` & 4-stage `IPipelineBehavior`. |
| **Add** | `ZiggyCreatures.FusionCache` + `.Backplane.StackExchangeRedis` + `.Serialization.SystemTextJson` (**MIT**) | T1 / T3 | ADR-0004 `.NET 10 HybridCache` provider with native Redis Pub/Sub cross-pod L1 eviction. |
| **Add** | `Respawn` (Apache-2.0), `PdfPig` (`UglyToad.PdfPig`, Apache-2.0) | T1 / T5 | Playbook 05 fast PG 17 Testcontainers reset & managed PDF verification. |
| **Add** | `MySqlConnector` (MIT), `Microsoft.Data.SqlClient` (MIT) | T4 | Playbook 04 `ISqlDriverStrategy` for MySQL & SQL Server (`HostNameInCertificate`). |
| **Add** | `OpenTelemetry.Extensions.Hosting`, `OpenTelemetry.Instrumentation.AspNetCore` (Apache-2.0) | T1 | Playbook 04 W3C `traceparent`, `SmkDoc.Platform` / `SmkDoc.Metrics`. |
| **Swap** | `Handlebars.Net` -> `Scriban` (BSD-2) | T5 | ADR-0005 sandboxed `LoopLimit` / `RecursiveLimit` + universal filters. |
| **Remove** | `SkiaSharp*`, `ZXing.Net.Bindings.SkiaSharp` -> pure `ZXing.Net` SVG (Apache-2.0) | T5 | Playbook 03 zero native graphics dependency on Linux containers. |
| **Retire** | `FluentAssertions` (migrate to `xUnit Assert.*`) | T1–T5 | Playbook 05 single assertion library; eliminates `v8+` commercial license risk. |
