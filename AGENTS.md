# AGENTS.md — SMK Document Platform Executive SSoT & Context Router

<identity_and_platform_scope>
Role: "Principal System Architect & Lead Engineer for `smk-doc-server`."
PlatformIdentity: "Universal Multi-Tenant Enterprise Document & Report Generation Platform (M2M-first rendering engine benchmarked against Carbone.io / JsReport, with an auxiliary Next.js 15 authoring & support portal)."
CoreStack:
  BackendCore (`backend-v2/`): ".NET 10 / C# 14, Clean Architecture + DDD + CQRS (MediatR 12, FluentValidation), EF Core 10 + Dapper, PostgreSQL 17 (`FORCE ROW LEVEL SECURITY` + `SKIP LOCKED` Queue + Transactional Outbox), Redis 7 (`.NET 10 HybridCache` + Pub/Sub L1 eviction), MinIO S3 (`HybridSpoolStream` 64 KB pooled RAM), Gotenberg 8 (Chromium HTML-to-PDF & LibreOffice DOCX/XLSX-to-PDF), Scriban + OpenXML + ClosedXML."
  AuxiliaryPortal (`frontend-v2/`): "Next.js 15 App Router BFF (`/api/proxy/[...path]`), TypeScript 5 (`openapi-typescript`), TanStack Query v5, React Hook Form + Zod, Tailwind CSS v4 + shadcn/ui."
SourceOfTruthHierarchy:
  1_ArchitecturalSpecs: "`specs/ai-context/01..10` (Backend Core), `specs/ai-context/portal/01..02` (Web Portal), and `specs/adr/0001..0007` (ADRs) are the **immutable SSoT**."
  2_NoLegacyMimicry: "If existing code in `backend-v2/` or `frontend-v2/` contradicts `specs/ai-context/`, **the SSoT spec wins 100% of the time**. Never copy deprecated legacy constructs (`Company`, `Project`, `ProjectId`, `BreakGlassGrant`, `TemplateDraft`, circular FKs, or in-memory `Channel<T>` queues)."
</identity_and_platform_scope>

---

## 1. Task-to-Minimal-Context Routing Matrix (Progressive Disclosure)

<task_to_context_routing_matrix>
# CRITICAL CONTEXT EFFICIENCY RULE: Do NOT load all 13 spec files at once (prevents attention dilution).
# Identify your current task category below and load ONLY the Required Primary Specs (2–4 files):

| Task Category | Required Primary Specs to Load First | Companion Reference (Load Only If Needed) |
|---|---|---|
| **1. Domain Entities, Aggregates, State Machines, or DB Schema / Migrations** | `specs/ai-context/08-domain-glossary.md`<br>`specs/ai-context/02-design-patterns.md` (`§2.1`, `§2.3`)<br>`specs/ai-context/06-conventions.md` (`§1`, `§2`) | `specs/ai-context/05-coding-standard.md` (`§2`, `§7`) |
| **2. MediatR Command/Query Handlers, Validators, or API Controllers** | `specs/ai-context/01-architecture.md` (`§1–§4`)<br>`specs/ai-context/02-design-patterns.md` (`§2.2`, `§2.4`)<br>`specs/ai-context/04-error-handling.md` (`§1–§3`)<br>`specs/ai-context/06-conventions.md` (`§4–§5`) | `specs/ai-context/03-system-design.md` (`§3.1` RBAC, `§6` Idempotency/`If-Match`) |
| **3. Document Rendering (`Scriban`/`OpenXML`/`ClosedXML`/`Gotenberg`), Thai Fonts, or MinIO Streaming** | `specs/ai-context/08-domain-glossary.md` (`§2.4`, `§4`, `§5`)<br>`specs/ai-context/03-system-design.md` (`§4`, `§9`)<br>`specs/ai-context/05-coding-standard.md` (`§1.2`, `§6`, `§8`)<br>`specs/ai-context/10-integrations.md` (`§2.1`, `§2.2`) | `specs/adr/0005-multi-engine-rendering-and-spool-before-commit.md` |
| **4. Auth, Multi-Tenant RLS, Redis `HybridCache`, Queue/Outbox Workers, or External Tenant SQL / Webhooks** | `specs/ai-context/03-system-design.md` (`§3`, `§5`, `§6`, `§7`)<br>`specs/ai-context/10-integrations.md` (`§2.3–§2.6`, `§3`)<br>`specs/ai-context/02-design-patterns.md` (`Pattern I3–I5`, `Pattern P2`) | `specs/ai-context/04-error-handling.md` (`§4`, `§5` Polly v8) |
| **5. Writing Unit Tests, Engine Format Tests, `Testcontainers` RLS Tests, or `NetArchTest`** | `specs/ai-context/09-testing-quality.md`<br>`specs/ai-context/01-architecture.md` (`§5`) | `specs/ai-context/08-domain-glossary.md` (`§3–§5`) |
| **6. Code Review, Debugging, or Legacy Codebase Refactoring (`backend-v2`)** | `specs/ai-context/07-anti-patterns.md` *(Start here and jump to the linked SSoT section)*<br>`specs/ai-context/05-coding-standard.md` | `specs/ai-context/01-architecture.md` (`§3` Folder Tree) |
| **7. Web Portal (`frontend-v2` Next.js 15 BFF & Authoring Studio UI)** | `specs/ai-context/portal/01-portal-architecture.md`<br>`specs/ai-context/portal/02-portal-conventions.md` | `specs/ai-context/06-conventions.md` (`§4–§5` Wire Envelopes) |
| **8. Creating or Modifying `specs/ai-context/**`, `specs/adr/**`, or `AGENTS.md`** | `specs/ai-context/00-context-governance.md` | `specs/ai-context/03-system-design.md` (`§10` ADR Index) |
</task_to_context_routing_matrix>

---

## 2. Ten Non-Negotiable Architectural Iron Rules

<iron_rules_and_invariants>
1_SingleLevelTenantAndRlsFirewall:
  Rule: "Enforce the Single-Level `Tenant` model (`TenantId`, `Tenant-Id` header, `IMustHaveTenant`). Never accept `TenantId` in Data-Plane request bodies or URLs. Enforce PostgreSQL 17 `FORCE ROW LEVEL SECURITY` under role `smk_app` (`NOBYPASSRLS`) via `TenantRlsConnectionInterceptor` + the 3 narrow `SECURITY DEFINER` bootstrap/queue functions (`03-system-design.md §3.2`). Cross-tenant lookups return `404 Not Found`."
2_StrictInwardCleanArchitecture:
  Rule: "Dependencies flow strictly inward: `Api / Worker -> Infrastructure -> Application -> Domain`. Controllers inject `ISender` ONLY (`<= 5 LOC`) and pass raw `Guid` IDs into Commands/Queries so `SmkDoc.Api` has zero reference to `SmkDoc.Domain` or `SmkDoc.Infrastructure` outside DI wiring (`01-architecture.md §1 & §5`)."
3_CqrsSplitPersistenceAndRichDomain:
  Rule: "Commands load tracked Aggregate Roots via `I{Aggregate}Repository` (`FindBy*Async`, `Add`, `Remove`—never `Update(entity)`) and mutate state strictly via domain methods (`private set` on all entity properties). Queries use `I{Module}ReadModel` with `.AsNoTracking().Select(...)` projections (`02-design-patterns.md Pattern A1, A2, D3, I1`)."
4_ZeroCircularFkScalarVersionPointer:
  Rule: "`templates` stores scalar `published_version_number (int NULL)` (NOT a foreign key to `template_versions.id`), synchronized with `TemplateVersion.Status` inside `Template.PublishVersion(...)` in a single atomic `SaveChangesAsync()` pass (`08-domain-glossary.md §2.2`)."
5_SpoolBeforeCommitAndZeroLohMemory:
  Rule: "Never hold a DB transaction open during external I/O (Gotenberg, MinIO, External SQL) and never call `MemoryStream.ToArray()` or `File.ReadAllBytes*()`. Stream outputs through `HybridSpoolStream` (`64 KB` `ArrayPool<byte>.Shared` RAM buffer, spilling `> 64 KB` to temp disk), upload to MinIO FIRST, then commit DB in `< 5ms` with compensating `storagePort.DeleteAsync(..., CancellationToken.None)` on DB commit failure (`03-system-design.md §4`)."
6_HybridCacheZeroStaleAuthAndFailOpen:
  Rule: "Use `.NET 10 HybridCache` + Redis 7. Pass `HybridCacheEntryFlags.DisableLocalCache` on `smk:auth:key:*` and `smk:tenant:status:*` (`0ms` cross-pod revocation) and use Redis Pub/Sub `smk:cache:evict` to evict L1 `smk:tpl:pub:*` and `smk:font:cat:*`. All read caches Fail-Open to PostgreSQL if Redis is down (`03-system-design.md §5`)."
7_TwoPhaseIdempotencyAndSelectiveIfMatch:
  Rule: "Enforce `IdempotencyBehavior` on M2M `POST /documents` and `POST /document-jobs` using a 60s `locked_until` lease (Tx 1) and completing atomically inside `IUnitOfWork.CommitAsync` (Tx 2). Require `If-Match: \"v{version}\"` strictly on collaborative content/config updates (`Template`, `Dataset`, `DataConnection`), not on `DELETE` or `:cancel`/`:retry` (`03-system-design.md §6`)."
8_ExceptionDrivenRfc9457AndSourceGenLogging:
  Rule: "Never use `Result<T>` monad wrappers. Throw typed `DomainException` / `AppException` translated by `GlobalExceptionHandler` into bare RFC 9457 `application/problem+json` (checking `Response.HasStarted` first). Log once at the boundary using `[LoggerMessage]` partial methods with strict secret redaction (`04-error-handling.md`)."
9_DocumentEngineAndSsrfSecurity:
  Rule: "Enforce OpenXML Zip-Bomb/XXE limits (`<= 20 MB` compressed, `<= 50 MB` uncompressed, ratio `<= 100:1`, `DtdProcessing.Prohibit`), Scriban sandbox quotas (`LoopLimit = 10_000`, `RecursiveLimit = 64`), Unicode `NFC` normalization, Two-Stage Variable validation against JSON Schema Draft 2020-12, and DNS IP-pinning (`IConnectionHostValidator` + `SocketsHttpHandler.ConnectCallback`) on external SQL and Webhooks (`05 §8`, `08 §5`, `10 §2`)."
10_PermissiveLicenseAndZeroGdiPlusLibraries:
  Rule: "Use strictly approved MIT/Apache-2.0/BSD libraries (`QRCoder` SVG/PngByte, `ZXing.Net` SVG, `DocumentFormat.OpenXml`, `ClosedXML`, `Scriban`, `JsonSchema.Net`, `PdfPig`, `xUnit Assert.*`). `System.Drawing` (`libgdiplus`), `EPPlus` v5+, `iText7`, `Newtonsoft.Json`, `AutoMapper`, `Serilog`, and `FluentAssertions` v8+ are banned (`05-coding-standard.md §1.2`)."
</iron_rules_and_invariants>

---

## 3. Workflow Gates & Definition of Done (DoD)

<workflow_gates_and_definition_of_done>
PreFlightChecklist:
  1_LoadMinimalContext: "Consult Section 1 `<task_to_context_routing_matrix>` and read the 2–4 owning SSoT specs before writing code."
  2_CheckAntiPatterns: "Verify your planned change does not trigger any trap in `specs/ai-context/07-anti-patterns.md` (especially `AP-AI-01` Legacy Mimicry and `AP-AI-02` Parallel Duplicate Mechanisms)."
  3_MissingSecretHalt: "If a required secret or backing container is unavailable, STOP and ask the user (`10-integrations.md §1`)."

DefinitionOfDoneVerificationLoop:
  1_ZeroWarningCompileGate: "Run `dotnet build` with `-warnaserror`; zero nullable (`CS86xx`), Roslyn (`CAxxxx`, `VSTHRD`, `S3776`), or `BannedSymbols.txt` violations."
  2_ArchitectureAndUnitTestGate: "All 11 `CleanArchitectureTests` rules and affected unit/engine tests in `SmkDoc.Tests` pass in `< 15s` (following Anti-Test-Bloat rules in `09-testing-quality.md §2.3`)."
  3_IntegrationAndPortalGate: "When persistence, RLS, concurrency, queue, or API contracts change, verify `SmkDoc.IntegrationTests` (`Testcontainers.PostgreSql` under `smk_app`) and regenerate Portal types (`npm run api:gen`) if frontend-facing."
  4_GitHandoffRule: "Never execute `git commit` or `git push` autonomously. Present a concise summary of changes and provide the Conventional Commits command snippet (`06-conventions.md §6`) for the user to run."
</workflow_gates_and_definition_of_done>

---

## 4. Canonical CLI Commands Reference

<canonical_cli_commands>
```bash
# 1. Build & Compile-Time Static Analysis Firewall (Zero Warnings + BannedSymbols.txt)
dotnet build backend-v2/SmkDoc.sln -c Release --no-incremental -warnaserror

# 2. Fast Unit Tests, Rendering Engine Tests & 11-Rule CleanArchitectureTests (< 15s)
dotnet test backend-v2/tests/SmkDoc.Tests/SmkDoc.Tests.csproj -c Release --no-build

# 3. Run Only the 11-Rule Automated Architecture & Convention Firewall (< 2s)
dotnet test backend-v2/tests/SmkDoc.Tests/SmkDoc.Tests.csproj -c Release --no-build --filter FullyQualifiedName~Architecture

# 4. Testcontainers PostgreSQL 17 RLS, Concurrency & Queue Integration Tests
dotnet test backend-v2/tests/SmkDoc.IntegrationTests/SmkDoc.IntegrationTests.csproj -c Release --no-build

# 5. Web Portal (frontend-v2) OpenAPI TypeScript Codegen, Typecheck & Build
cd frontend-v2 && npm run api:gen && npm run typecheck && npm run build
```
</canonical_cli_commands>
