# 06 — Naming Conventions, Database Identifiers, REST API Wire Contracts & Git Standards

<context_scope>
DocumentId: 06-conventions
Role: Authoritative SSoT for C# lexical casing and role-based suffix taxonomy, PostgreSQL 17 snake_case schema and constraint naming, file/namespace/.editorconfig layout rules, REST API URI and header conventions, HTTP 2xx success status codes, ApiResponse<T> wire envelopes, OpenAPI 3.1 metadata rules, and English/Git Conventional Commits governance.
PriorityOrder:
  1_UniversalStandard: C# lexical naming & role-based suffix taxonomy (Section 1), file/namespace/.editorconfig formatting rules (Section 3), and English/Git Conventional Commits standards (Section 6).
  2_SystemAndToolingStandard: PostgreSQL 17 table/column/constraint naming conventions (Section 2), REST API URI/verb/header/query-parameter conventions (Section 4), and HTTP 2xx status codes, response envelopes & OpenAPI 3.1 metadata (Section 5).
  3_DomainWorkflowApplication: Control-plane vs. Data-plane URI routing discipline, Google AIP-136 `:verb` state-transition endpoints, and AI convention guardrails (Section 7).
DoNotDuplicateHere:
  - Solution directory tree & 3-zone interface placement -> see `01-architecture.md`
  - Pattern AST skeletons (including Pattern P1 Controller Return Archetypes) & DI lifetimes -> see `02-design-patterns.md`
  - Idempotency & If-Match concurrency state machines -> see `03-system-design.md`
  - HTTP 4xx/5xx status mapping & RFC 9457 ProblemDetails schema -> see `04-error-handling.md`
  - System.Text.Json serializer options & C# 14 language idioms -> see `05-coding-standard.md`
</context_scope>

---

## 1. C# Lexical Naming & Role-Based Suffix Taxonomy

<csharp_naming_and_suffix_taxonomy>

### 1.1 Lexical Casing Rules

| Construct | Casing Style | Canonical Example | Notes / Constraints |
|---|---|---|---|
| **Namespaces, Types, Records, Enums, Public Members** | `PascalCase` | `TemplateVersion`, `PublishVersion` | Never use SCREAMING_CAPS or underscores in C# identifiers. |
| **Interfaces** | `IPascalCase` | `ITemplateRepository`, `IStoragePort` | Always prefix with `I`. |
| **Generic Type Parameters** | `TPascalCase` | `TRequest`, `TResponse`, `TId` | Use descriptive names (`TId`, `TDto`) when more than one parameter exists. |
| **Parameters & Local Variables** | `camelCase` | `templateId`, `expectedVersion`, `ct` | Standardize `CancellationToken` parameter name as `ct` (or `stoppingToken` in `BackgroundService`). |
| **Private Instance Fields (Non-Primary Ctor)** | `_camelCase` | `_versions`, `_domainEvents`, `_engines` | Prefer Primary Constructors for DI and C# 14 `field` keyword for properties (`05-coding-standard.md`). |
| **Constants & Static Readonly Fields** | `PascalCase` | `SectionName`, `MaxRetryAttempts` | Do NOT use `UPPER_SNAKE_CASE` for C# `const` fields (reserve `UPPER_SNAKE_CASE` strictly for wire `errorCode` string values and env vars). |
| **Async Methods** | `*Async` suffix | `FindByIdAsync`, `CommitAsync` | Mandatory on all async methods **except** MediatR `Handle`, Controller actions, and `IExceptionHandler.TryHandleAsync` where the framework interface dictates the name. |

### 1.2 Architectural Stereotype & Suffix Taxonomy (SSoT)
Every class and interface MUST use its canonical stereotype suffix. Inventing synonym suffixes is prohibited:

| Architectural Stereotype | Owning Layer | Mandatory Naming Pattern | Canonical Method / Property Naming | Banned Synonyms (`❌`) |
|---|---|---|---|---|
| **Strongly-Typed ID** | `Domain/{Module}/ValueObjects/` | `{Entity}Id` | `Value`, `static New()` | `*Identifier`, `*Key` |
| **Aggregate Write Repository** | `Domain/{Module}/` $\rightarrow$ `Infra/Persistence/Repositories/` | `I{Aggregate}Repository` / `{Aggregate}Repository` | `FindByIdAsync`, `FindBy*Async`, `ExistsBy*Async`, `Add`, `Remove` | `*Store`, `*Dao`, `GetByIdAsync`, `Update`, `Delete` |
| **Module ReadModel (CQRS Read)** | `App/Features/{Module}/Abstractions/` $\rightarrow$ `Infra/Persistence/ReadModels/` | `I{Module}ReadModel` / `{Module}ReadModel` | `FindByIdAsync`, `List*Async`, `Exists*Async` | `I*Queries`, `I*QueryService`, `I*Finder` |
| **Cross-Module Narrow Read Port** | `App/Features/{Module}/Abstractions/` | `I{Concept}Reader` | `Get*Async` (e.g., `IPublishedTemplateReader`, `ITenantQuotaReader`, `ITenantStatusReader`) | `I*Provider`, `I*Helper` |
| **Stateless Application Engine** | `App/Features/{Module}/Abstractions/` | `I{Concept}Engine` / `I{Concept}Synthesizer` | `IDataBindingEngine`, `IDocumentSynthesizer` | `*Manager`, `*Processor`, `*Coordinator` |
| **Cross-Cutting Platform Port** | `App/Common/Interfaces/` | `I{Concept}Port` / `I{Concept}` | `IStoragePort`, `IDocumentJobQueue`, `IEventBus`, `IEmailSender`, `IWebhookDispatcher`, `ITenantContext`, `IUnitOfWork` | `*Service`, `*Util`, `*Wrapper` |
| **CQRS Command Slice** | `App/Features/{Module}/{Slice}/` | `{Verb}{Noun}Command`<br>`{Verb}{Noun}CommandHandler`<br>`{Verb}{Noun}CommandValidator` | `Handle(TCommand command, CancellationToken ct)` | `*CommandRequest`, `*UseCase`, `*Interactor` |
| **CQRS Query Slice** | `App/Features/{Module}/{Slice}/` | `Get{Noun}ByIdQuery` / `List{Nouns}Query`<br>`{Query}Handler`<br>`{Query}Validator` | `Handle(TQuery query, CancellationToken ct)` | `Find*Query`, `Search*Request` |
| **Application Output DTO** | `App/Features/{Module}/{Slice}/` | `{Noun}Dto` | `TemplateDto`, `DocumentJobStatusDto` | `*ViewModel`, `*Model`, `*Result`, `*Response` |
| **Pure DTO Mapping Extension** | `App/Features/{Module}/` | `{Aggregate}Mappings` (`extension(T)`) | `ToDto()`, `ToSummaryDto()` | `*Mapper`, `*Converter`, `*Helper` |
| **HTTP Request Body Contract** | `Api/Contracts/{Module}/` | `{Verb}{Noun}Request` | `CreateTemplateRequest`, `PublishTemplateRequest` | `*Dto`, `*Input`, `*Payload` |
| **Domain Event** | `Domain/{Module}/Events/` | `{Noun}{PastTenseVerb}DomainEvent` | `TemplatePublishedDomainEvent`, `ApiKeyRevokedDomainEvent` | `*Event` (without `DomainEvent`), `*Notification` |
| **Typed Configuration Options** | `Infra/{Subsystem}/` | `{Subsystem}Options` | `public const string SectionName = "...";` | `*Settings`, `*Config`, `*Configuration` |
</csharp_naming_and_suffix_taxonomy>

---

## 2. PostgreSQL 17 Database Schema & MinIO Object Storage Key Conventions

<database_and_storage_naming_conventions>

### 2.1 PostgreSQL 17 Schema & Identifier Naming (`.UseSnakeCaseNamingConvention()`)

| Database Object | Naming Format | Canonical Examples | Mandatory Rule |
|---|---|---|---|
| **Tables** | Plural `snake_case` | `tenants`, `users`, `api_keys`, `templates`, `template_versions`, `fonts`, `data_connections`, `datasets`, `documents`, `document_jobs`, `document_job_items`, `generation_logs`, `outbox_messages`, `idempotency_records` | Never use singular table names or quoted `"PascalCase"` identifiers in PostgreSQL. |
| **Columns** | Singular `snake_case` | `id`, `tenant_id`, `version`, `created_at`, `updated_at`, `is_active`, `storage_key`, `sha256_hex`, `variable_schema` | Foreign keys follow `{referenced_singular_table}_id` (e.g., `template_id`, `tenant_id`). Booleans prefix with `is_`, `has_`, or `can_`. Timestamps use `timestamptz` (`_at` suffix, e.g., `created_at`, `published_at`). |
| **Primary Key Constraints** | `pk_{table}` | `pk_templates`, `pk_document_jobs` | Single UUID (`uuid`) primary key (or composite key on join tables). |
| **Foreign Key Constraints** | `fk_{table}_{target_table}_{column}` | `fk_template_versions_templates_template_id` | Explicitly define `OnDelete` behavior (`Restrict` by default for tenant aggregates; never accidental `Cascade` on audit logs or documents). |
| **Unique Constraints & Indexes** | `uq_{table}_{col1}_{col2}` | `uq_templates_tenant_id_slug`<br>`uq_idempotency_records_tenant_id_credential_id_key` | **Critical:** Deterministic `uq_*` names are required so `UnitOfWork.CommitAsync` can map PostgreSQL `23505` `ConstraintName` to specific `409 Conflict` error codes (`02-design-patterns.md` Pattern I1). |
| **Non-Unique Indexes** | `ix_{table}_{col1}_{col2}` | `ix_document_jobs_status_next_available_at` | Always place `tenant_id` as the leading column on tenant-scoped composite B-Tree indexes. |

### 2.2 MinIO S3 Object Storage Key Naming Conventions (SSoT)
All persistent objects stored in MinIO (via `IStoragePort`) MUST use deterministic lowercase hyphenated UUIDs (`D` format) and follow this tenant-partitioned hierarchy:

| Artifact Category | Logical Bucket / Prefix | Canonical Object Key Pattern | Retention & Lifecycle Policy |
|---|---|---|---|
| **Template Source Files** | `StorageBuckets.Templates` (`smk-artifacts`) | `tenants/{tenantId}/templates/{templateId}/v{versionNumber}/template.{ext}` (`html`, `docx`, `xlsx`) | Retained permanently across published/archived versions for audit reproducibility. |
| **Rendered Single / Item Documents** | `StorageBuckets.Documents` (`smk-artifacts`) | `tenants/{tenantId}/documents/{yyyy}/{MM}/{documentId}.{ext}` (`pdf`, `docx`, `xlsx`) | Partitioned by UTC year/month (`{yyyy}/{MM}`); purged by `RetentionCleanupWorker` after tenant retention window expires. |
| **Batch Job ZIP Archives & Manifest** | `StorageBuckets.Jobs` (`smk-artifacts`) | `tenants/{tenantId}/jobs/{jobId}/archive.zip`<br>`tenants/{tenantId}/jobs/{jobId}/manifest.json` | Packaged on `DocumentJob` completion (`Succeeded` or `PartiallySucceeded`); purged per job retention policy. |
| **Offloaded Audit Payloads (`> 16 KB`)** | `StorageBuckets.Logs` (`smk-artifacts`) | `tenants/{tenantId}/logs/{yyyy}/{MM}/{generationLogId}.json.gz` | Stores compressed render input `variables` payloads exceeding `16 KB` (smaller payloads live inline in `generation_logs.inline_payload_json`); served via `GET /api/v1/logs/{id}/payload`. |
| **Tenant Custom Fonts** | `StorageBuckets.Fonts` (`smk-artifacts`) | `tenants/{tenantId}/fonts/{fontId}/{slug}.{ext}` (`ttf`, `otf`, `woff2`) | Cached locally on worker/render nodes via `Sha256Hex` fingerprint. |
</database_and_storage_naming_conventions>

---

## 3. File, Namespace & `.editorconfig` Formatting Conventions

<file_namespace_and_editorconfig>
FileAndNamespaceRules:
  1_OnePublicTypePerFile:
    Rule: "Each public class, interface, enum, or top-level record MUST reside in its own `.cs` file named identically to the type (`Template.cs`, `CreateTemplateCommandHandler.cs`)."
    Exception: "A tightly coupled single-line child record (e.g., `ValidationErrorEntry` inside `ValidationException.cs`) may share the file if the entire file remains `< 150 LOC`."
  2_NamespaceMatchesFolderTopology:
    Rule: "Use file-scoped namespaces (`namespace SmkDoc.Application.Features.Authoring.CreateTemplate;`) matching the physical directory path 1:1."
  3_EditorConfigAuthority:
    Rule: "The root `.editorconfig` is the machine-enforced source of truth (`<EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>`): UTF-8 encoding, `lf` line endings, 4-space indentation (2 spaces for YAML/JSON), `using` directives outside the namespace sorted alphabetically with `System.*` first, and Allman braces `{` on a new line for C#."
</file_namespace_and_editorconfig>

---

## 4. REST API URI, Custom Action (`:verb`), Header & Query Conventions

<rest_api_uri_and_header_conventions>

### 4.1 URI Structure & Google AIP-136 Custom Action (`:verb`) Syntax
- **Versioned Prefix & Casing:** All business endpoints begin with `/api/v1/` (except `/health/live` and `/health/ready`). Path segments use **plural lowercase `kebab-case` nouns** (`/api/v1/data-connections`, `/api/v1/document-jobs`, `/api/v1/staged-templates`).
- **Control Plane vs. Data Plane Routing (`01-architecture.md` Section 4):**
  - **Control Plane (`RequireSuperAdmin`):** `/api/v1/management/tenants`, `/api/v1/management/tenants/{tenantId:guid}/quotas`.
  - **Data Plane:** `/api/v1/templates`, `/api/v1/documents`, `/api/v1/document-jobs`. **NEVER embed `/tenants/{tenantId}` in Data-Plane URLs**—tenancy is carried exclusively via the `Tenant-Id` HTTP header.
- **State-Transition Custom Actions (`:{verb}` per Google AIP-136):**
  - When an operation performs a domain state transition or non-CRUD action on a specific resource instance, append `:{kebab-verb}` using `POST`:
    - `POST /api/v1/templates/{id:guid}:publish`
    - `POST /api/v1/templates/{id:guid}:deactivate`
    - `POST /api/v1/document-jobs/{id:guid}:cancel`
    - `POST /api/v1/document-jobs/{id:guid}:retry`
    - `POST /api/v1/data-connections/{id:guid}:test`
  - Collection-level functional endpoints use sub-paths: `POST /api/v1/documents/preview`, `POST /api/v1/templates/{id:guid}/validate-payload`.

### 4.2 Standardized HTTP Header Catalog
| Header Name | Direction | Format / Example | Scope & Enforcement Rule |
|---|---|---|---|
| **`Authorization`** | Request | `ApiKey smk_live_{12char}_{secret}` or `Bearer {jwt}` | Mandatory on all endpoints except `/health/*` and `/api/v1/auth/login`. |
| **`Tenant-Id`** | Request | `{uuid}` (`0195f3e0-7c1a-7000-8000-000000000001`) | Mandatory on 100% of Data-Plane requests. Missing header returns `400 TENANT_CONTEXT_REQUIRED`. |
| **`Idempotency-Key`** | Request | `{string 1..128 ASCII chars}` | Mandatory on `POST /api/v1/documents` and `POST /api/v1/document-jobs` (`03-system-design.md` Section 6.1). |
| **`If-Match`** | Request | `"v{version}"` (e.g., `"v3"`) | Mandatory strictly on collaborative update endpoints (`PUT/PATCH /api/v1/templates/{id}/**`, `PUT /api/v1/datasets/{id}`, `PUT /api/v1/data-connections/{id}`) per `03-system-design.md` Section 6.2. |
| **`ETag`** | Response | `"v{version}"` (quoted string, e.g., `"v3"`) | Emitted on single-resource `GET`, `201 Created`, and `200 OK` mutation responses for versioned aggregates. |
| **`Location`** | Response | `/api/v1/document-jobs/{id}` | Emitted on `201 Created` and `202 Accepted` responses. |
| **`Retry-After`** | Response | Integer seconds (e.g., `2` or `15`) | Emitted on `202 Accepted` (job polling hint), `409 IDEMPOTENCY_IN_PROGRESS`, and `429 RATE_LIMIT_EXCEEDED`. |
| **`X-Content-SHA256`** | Response | 64-char lowercase hex string | Emitted on binary document download responses (`GET /api/v1/documents/{id}/download`). |

### 4.3 Query String Parameters (Pagination, Sorting & Filtering)
- All query string parameter names use `camelCase`.
- **Offset Pagination:** `?page=1&pageSize=20` (`page >= 1`, `pageSize` clamped to `1..100`, default `20`).
- **Cursor Pagination (High-Volume Logs/Jobs):** `?cursor={opaqueToken}&limit=50` (`limit` clamped to `1..100`, default `50`).
- **Sorting & Filtering:** `?sort=-createdAt,name` (leading `-` denotes `DESC`, otherwise `ASC` against an explicit allow-list of sortable columns) and exact field filters (`?status=Published&search=invoice`).
</rest_api_uri_and_header_conventions>

---

## 5. HTTP `2xx` Success Status Codes, Response Envelopes & OpenAPI 3.1 Contracts

<http_success_envelopes>
# Note: For C# Controller AST implementation of these 5 return archetypes, see 02-design-patterns.md Pattern P1.
# All 4xx and 5xx errors return bare RFC 9457 `application/problem+json` WITHOUT ApiResponse<T> wrapping (see 04-error-handling.md).

### 5.1 Canonical HTTP Method & `2xx` Status Code Matrix
| Operation Type | HTTP Verb & Route Archetype | Success Status | Response Body / Wire Wrapper | Mandatory Response Headers |
|---|---|---|---|---|
| **Get Single Resource** | `GET /api/v1/templates/{id}` | `200 OK` | `ApiResponse<TDto>` | `ETag: "v{version}"` (on versioned entities) |
| **List Resources (Offset)** | `GET /api/v1/templates?page=1&pageSize=20` | `200 OK` | `PagedApiResponse<TDto>` | None |
| **List Stream (Cursor)** | `GET /api/v1/logs?cursor=...&limit=50` | `200 OK` | `CursorPagedApiResponse<TDto>` | None |
| **Create Resource (Sync)** | `POST /api/v1/templates`<br>`POST /api/v1/documents` (Pipeline A) | `201 Created` | `ApiResponse<TDto>` | `Location: /api/v1/{resource}/{id}`, `ETag: "v1"` |
| **Enqueue Async Job** | `POST /api/v1/document-jobs` (Pipeline C) | `202 Accepted` | `ApiResponse<DocumentJobStatusDto>` | `Location: /api/v1/document-jobs/{id}`, `Retry-After: 2` |
| **Update / State Action** | `PUT /api/v1/templates/{id}`<br>`POST /api/v1/templates/{id}:publish` | `200 OK` | `ApiResponse<TDto>` | `ETag: "v{newVersion}"` |
| **Stream Binary File** | `GET /api/v1/documents/{id}/download`<br>`POST /api/v1/documents/preview` (Pipeline B) | `200 OK` | Raw binary stream (`FileStreamResult`) | `Content-Type`, `Content-Disposition`, `X-Content-SHA256` |
| **Delete / Revoke** | `DELETE /api/v1/api-keys/{id}` | `204 No Content` | **Empty body** (0 bytes) | None |

### 5.2 Canonical JSON Envelope Schemas (`camelCase`)
```json
// 1. Single Resource Envelope: ApiResponse<T>
{
  "data": {
    "id": "0195f3e0-7c1a-7000-8000-000000000010",
    "name": "Monthly Sales Summary Report",
    "slug": "monthly-sales-summary-report",
    "version": 3,
    "isActive": true,
    "createdAt": "2026-11-28T02:00:00Z",
    "updatedAt": "2026-11-28T02:15:00Z"
  }
}

// 2. Offset Paginated Envelope: PagedApiResponse<T>
{
  "data": [
    {
      "id": "0195f3e0-7c1a-7000-8000-000000000010",
      "name": "Monthly Sales Summary Report",
      "slug": "monthly-sales-summary-report"
    }
  ],
  "meta": {
    "page": 1,
    "pageSize": 20,
    "totalCount": 142,
    "totalPages": 8,
    "hasNextPage": true,
    "hasPreviousPage": false
  }
}

// 3. Cursor Paginated Envelope: CursorPagedApiResponse<T>
{
  "data": [
    {
      "id": "0195f3e5-9b00-7000-8000-000000000099",
      "documentId": "0195f3e5-8a00-7000-8000-000000000088",
      "pipeline": "SyncSingle",
      "status": "Succeeded",
      "renderDurationMs": 312,
      "createdAt": "2026-11-28T02:18:00Z"
    }
  ],
  "meta": {
    "nextCursor": "MjAyNi0xMS0yOFQwMjoxODowMFpfMDE5NWYzZTUtOWIwMA==",
    "limit": 50,
    "hasMore": true
  }
}
```

### 5.3 OpenAPI 3.1 (`Microsoft.AspNetCore.OpenApi`) & Scalar Metadata Conventions
To ensure 100% machine-readable contracts for M2M integrators, Portal TypeScript codegen (`openapi-typescript`), and Contract Parity Tests (`09-testing-quality.md`):
- **Action-Level Typed Success Contract:** Every Controller action MUST declare its exact `2xx` return type using C# generic attributes (`[ProducesResponseType<ApiResponse<TemplateDto>>(StatusCodes.Status200OK)]`, `[ProducesResponseType<PagedApiResponse<TemplateSummaryDto>>(StatusCodes.Status200OK)]`, `[ProducesResponseType(StatusCodes.Status204NoContent)]`) as shown in `02-design-patterns.md` Pattern P1.
- **Centralized Error & Header OpenAPI Transformer (DRY Controllers):** Do **NOT** clutter every Controller action with repetitive `[ProducesResponseType(typeof(ProblemDetails), 400/401/403/404/409/422/500)]` attributes. Register a single `IOpenApiOperationTransformer` in `SmkDoc.Api/Extensions/` that automatically attaches:
  - Standard RFC 9457 `application/problem+json` response schemas (`400`, `401`, `403`, `404`, `409`, `412`, `422`, `428`, `429`, `500`, `503`).
  - Required request headers (`Tenant-Id` on all Data-Plane operations, `Idempotency-Key` on idempotent `POST` endpoints, and `If-Match` on `[FromIfMatch]` endpoints).
- **Deterministic `operationId` & XML Summary:** Every action includes a concise `/// <summary>` XML comment and generates a deterministic `operationId` formatted as `{Module}_{Action}` (e.g., `Templates_Publish`, `Documents_Generate`).
</http_success_envelopes>

---

## 6. English Language Policy & Git / Conventional Commits Standard

<git_and_language_conventions>
LanguagePolicy:
  SourceCodeAndTelemetry: "100% of C#/TypeScript identifiers, comments, XML docs, log message templates, exception messages, database identifiers, and Git commits MUST be written in **English (US)**."
  PermittedThaiUsage: "Thai text is permitted strictly in: (1) Test fixture data verifying Thai font/glyph shaping and word-break rendering in PDF/DOCX/XLSX, and (2) Web Portal UI translation dictionaries."

GitAndCommitStandards:
  BranchNaming: "`{type}/{kebab-case-summary}` where `{type}` is one of `feat`, `fix`, `refactor`, `perf`, `test`, `docs`, `chore` (e.g., `feat/authoring-staged-template`, `refactor/single-level-tenant`)."
  ConventionalCommitsFormat: "`<type>(<scope>): <imperative-summary>` (<= 72 characters, lowercase imperative verb, no trailing period)."
  ApprovedCommitScopes:
    - "Domain Modules: `tenancy`, `identity`, `authoring`, `integration`, `rendering`"
    - "Platform Layers & Specs: `api`, `worker`, `infra`, `domain`, `portal`, `ai-context`, `adr`, `ci`"
  AtomicCommitRule: "Each commit must leave the solution in a compilable, test-passing state. Never mix unrelated module changes or formatting sweeps with functional changes."
</git_and_language_conventions>

---

## 7. AI Convention Guardrails

<ai_convention_guardrails>
# Explicit guardrails reinforcing Sections 1–6 against common LLM naming, routing, and wire-format drift.

Trap1_InventingNonStandardInterfaceOrClassSuffixes:
  Symptom: "Naming a read-side interface `ITemplateQueries`, `ITemplateQueryService`, or `ITemplateFinder`, or creating a `TemplateManager` / `TemplateHelper` class."
  WhyBad: "Fragments codebase discoverability and violates the locked stereotype taxonomy in `01-architecture.md` and `02-design-patterns.md` (violates Section 1.2)."
  Guardrail: "Use the exact suffix from Section 1.2: `I{Module}ReadModel` for module read projections, `I{Concept}Reader` for cross-module narrow read ports, and `I{Aggregate}Repository` for aggregate write persistence."

Trap2_EmbeddingTenantIdInDataPlaneRoutes:
  Symptom: "Defining a Data-Plane controller route as `[Route(\"api/v1/tenants/{tenantId:guid}/templates\")]` or `[Route(\"api/v1/projects/{projectId}/templates\")]`."
  WhyBad: "Violates the Single-Level Tenant ingress resolution model where Data-Plane tenancy comes exclusively from the `Tenant-Id` header (violates Section 4.1 & `01-architecture.md` Section 4)."
  Guardrail: "Use flat Data-Plane routes (`/api/v1/templates`, `/api/v1/documents`) with the `Tenant-Id` header. Reserve `/api/v1/management/tenants/{tenantId:guid}` strictly for SuperAdmin Control-Plane endpoints."

Trap3_WrappingErrorsOrBinaryStreamsInApiResponseEnvelope:
  Symptom: "Returning `BadRequest(new ApiResponse<object>(Error: ...))` on `4xx/5xx` errors, or returning a Base64-encoded PDF inside `ApiResponse<string>`."
  WhyBad: "Breaks RFC 9457 `application/problem+json` compliance (`04-error-handling.md`) and causes 33% Base64 size bloat plus LOH memory spikes on document downloads (violates Section 5.1)."
  Guardrail: "Use `ApiResponse<T>` / `PagedApiResponse<T>` strictly for `200`/`201`/`202` JSON responses. Stream binary files via `FileStreamResult`, return empty `204 No Content` on deletes, and let `GlobalExceptionHandler` emit bare RFC 9457 `ProblemDetails` on all `4xx`/`5xx` errors."

Trap4_UnquotedOrMalformedETagHeader:
  Symptom: "Emitting `ETag: 3` or `ETag: v3` without double quotes."
  WhyBad: "Violates RFC 9110 HTTP ETag syntax (which requires double-quoted opaque strings), causing standard HTTP proxies and browsers to drop or reject the `If-Match` header (violates Section 4.2)."
  Guardrail: "Always format and parse ETags as double-quoted version strings: `\"v{version}\"` (e.g., `\"v3\"`)."

Trap5_UsingSlashInsteadOfColonForCustomStateActions:
  Symptom: "Routing state-transition actions as `PUT /api/v1/templates/{id}/publish` or `DELETE /api/v1/document-jobs/{id}/cancel` when `02-design-patterns.md` and `03-system-design.md` specify `:publish` and `:cancel`."
  WhyBad: "Creates routing inconsistencies between specs and OpenAPI contracts (violates Section 4.1 Google AIP-136 rule)."
  Guardrail: "Use `POST /api/v1/{resource}/{id}:{verb}` (`:publish`, `:deactivate`, `:cancel`, `:retry`, `:test`) for custom state-transition actions on a resource instance."

Trap6_PascalCaseOrAdHocConstraintNamesInPostgreSql:
  Symptom: "Allowing EF Core to create quoted `\"Templates\"` tables or auto-generated `IX_Templates_TenantId_Slug` index names."
  WhyBad: "Forces double-quoting in every Dapper/RLS query and breaks deterministic `uq_{table}_{columns}` constraint name matching in `UnitOfWork` (`02-design-patterns.md` Pattern I1) (violates Section 2)."
  Guardrail: "Enforce `.UseSnakeCaseNamingConvention()` and explicitly name unique constraints `uq_{table}_{columns}` in `IEntityTypeConfiguration<T>`."

Trap7_UsingUpperSnakeCaseForCSharpConstants:
  Symptom: "Declaring `public const int MAX_RETRY_COUNT = 3;` in C# classes."
  WhyBad: "Violates standard .NET Framework Design Guidelines and `.editorconfig` naming rules (violates Section 1.1)."
  Guardrail: "Use `PascalCase` for all C# constants (`public const int MaxRetryCount = 3;`). Reserve `UPPER_SNAKE_CASE` strictly for string values of wire error codes (`\"VALIDATION_FAILED\"`) and OS environment variables."
</ai_convention_guardrails>
