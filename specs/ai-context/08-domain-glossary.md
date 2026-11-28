# 08 — Domain Glossary, Aggregate Architecture, Database Schema & Universal Rendering Contracts

<context_scope>
DocumentId: 08-domain-glossary
Role: Authoritative SSoT for the platform Ubiquitous Language (Thai <-> English), the Single-Level Tenant model, the 9 Domain Aggregate Roots, the 14-table PostgreSQL 17 schema blueprint (zero circular FKs via scalar PublishedVersionNumber), multi-format conversion matrix (HTML/DOCX/XLSX to PDF/Office/CSV), hybrid Push+Pull data binding, lifecycle state machines, Batch PartiallySucceeded contracts, two-stage template variable resolution, universal report filters/aggregations, and multi-locale + Thai typography specifications.
PriorityOrder:
  1_UniversalStandard: Platform positioning, Ubiquitous Language dictionary, Single-Level Tenant boundary rules, and Aggregate Root transactional consistency laws (Sections 1 & 2).
  2_SystemAndToolingStandard: Canonical 14-table PostgreSQL 17 schema blueprint, Multi-Format Conversion & Hybrid Data-Binding rules, lifecycle state machines, and Batch Partial-Failure archive/manifest contracts (Sections 2, 3 & 4).
  3_DomainWorkflowApplication: Two-stage missing/null template variable policy, Universal Formatter/Aggregation/Barcode filters, Multi-Locale & Thai typography specifications (Google Fonts + MinIO custom fonts), and AI domain guardrails (Sections 5 & 6).
DoNotDuplicateHere:
  - Module folder trees & cross-module port locations -> see `01-architecture.md`
  - Aggregate Root C# AST skeletons (Pattern D1..D3) -> see `02-design-patterns.md`
  - Pipeline A/B/C execution flows & Redis HybridCache TTL table -> see `03-system-design.md`
  - PostgreSQL snake_case & MinIO object key naming patterns -> see `06-conventions.md`
</context_scope>

---

## 1. Platform Positioning, Ubiquitous Language (Thai $\leftrightarrow$ English) & Single-Level Tenancy

<ubiquitous_language_glossary>
PlatformPositioning:
  Identity: "`smk-doc-server` is a **Universal Multi-Tenant Enterprise Document & Report Generation Platform** (benchmarked against Carbone.io / JsReport, enhanced with built-in SQL dataset federation, durable batch orchestration, and multi-locale / Thai typography intelligence)."
  SupportedUseCases: "Transactional documents (invoices, receipts, contracts, certificates), high-density tabular BI/financial reports (landscape multi-page tables with subtotals/aggregations), and operational labels/manifests (custom page sizes with inline QR codes and 1D/2D barcodes)."

### 1.1 Canonical Domain Terminology (SSoT)
Every class, property, database table, API contract, and conversation MUST use the canonical English term below. Retired legacy terms (`Company`, `Project`, `ProjectId`, `BreakGlassGrant`, `TemplateDraft`) are strictly banned:

| Canonical Term | Thai Domain Meaning (ความหมายในโดเมน) | Owning Module | Precise Architectural Definition & Scope | Retired Legacy Terms (`❌ Banned`) |
|---|---|---|---|---|
| **`Tenant`** | ผู้เช่าพื้นที่ระบบ / หน่วยงานธุรกิจ | `Tenancy` | Single-level organizational isolation boundary owning templates, datasets, fonts, API keys, and documents. Identified by `TenantId` (`Tenant-Id` HTTP header). | `Company`, `Project`, `Workspace`, `ProjectId` |
| **`TenantQuota` & `WebhookConfig`** | โควตาและการตั้งค่า Webhook ของผู้เช่า | `Tenancy` | JSONB Value Objects on `Tenant`: `TenantQuota` governs max templates, RPM rate limits, storage quota, and batch size; `WebhookConfig` (`tenants.webhook_config`) stores the tenant's M2M `CallbackUrl`, key-versioned `EncryptedHmacSecret` (`v{keyId}:...`), and `IsEnabled` flag (stored in JSONB on `tenants`; extensible to a child table if multi-webhook subscriptions are needed in a future phase). | `ProjectLimit`, `CompanyPlan` |
| **`User` & `TenantMember`** | ผู้ใช้งานพอร์ทัล และสิทธิ์ในแต่ละผู้เช่า | `Identity` | Human account authenticating via JWT (`SystemRole`: `SuperAdmin` or `User`). `TenantMember` binds a `User` to a `Tenant` with a `TenantRole` (`Admin`, `Author`, `Viewer`). | `Account`, `BreakGlassGrant`, `ProjectMember` |
| **`ApiKey`** | กุญแจเชื่อมต่อระบบอัตโนมัติ (M2M) | `Identity` | Tenant-scoped M2M credential (`smk_live_{12charPrefix}_{secret}`) stored as an HMAC-SHA256 hash with `ApiKeyScope` (`ReadOnly` or `ReadWrite`). | `ClientToken`, `ServiceAccountKey` |
| **`StagedTemplate`** | ไฟล์แม่แบบพักชั่วคราวรอตรวจสอบ | `Authoring` | Ephemeral 30-minute Redis session (`smk:staged:{tenantId}:{stagedId}`) holding an uploaded file and auto-extracted variable tags before committing as a persistent `TemplateVersion`. | `TemplateDraft`, `TempUpload`, `PendingTemplate` |
| **`Template`** | แม่แบบเอกสาร/รายงาน (Aggregate Root) | `Authoring` | Logical document/report definition identified by `(TenantId, TemplateSlug)`, holding scalar `PublishedVersionNumber` (`int?`) and owning an append-only history of `TemplateVersion` children. | `DocumentTemplate`, `FormLayout` |
| **`TemplateVersion`** | รุ่นของแม่แบบเอกสาร | `Authoring` | Specific revision (`VersionNumber`: `1, 2, 3...`) of a `Template` holding `StorageKey`, `TemplateFormat` (`Html`, `Docx`, `Xlsx`), `VariableSchema` (JSON Schema Draft 2020-12), `RenderProfile`, `DatasetBindings`, and `Status` (`Draft`, `Published`, `Archived`). | `TemplateRevision`, `PublishedTemplate` |
| **`RenderProfile`** | โปรไฟล์ตั้งค่าหน้ากระดาษและภาษา | `Authoring` | Value Object (JSONB on `TemplateVersion`, overridable per render call) defining `PageSize` (`A4`, `A3`, `Letter`, `Legal`, `CustomMm`), `Orientation` (`Portrait`, `Landscape`), `MarginsMm`, `HeaderHtml`, `FooterHtml`, `DefaultLocale` (`th-TH`, `en-US`), and `DefaultTimeZone` (`Asia/Bangkok`, `UTC`). | `PageSettings`, `PrintConfig` |
| **`Font`** | ฟอนต์ที่ลงทะเบียนในระบบ | `Authoring` | Custom `.ttf`/`.otf`/`.woff2` typeface uploaded by a tenant into MinIO (`tenants/{tenantId}/fonts/...`) and injected into rendering engines alongside pre-installed Google Fonts (`Sarabun`, `Noto Sans Thai`). | `TypefaceFile`, `CustomFontAsset` |
| **`DataConnection`** | การเชื่อมต่อฐานข้อมูลภายนอกของผู้เช่า | `Integration` | SSRF-guarded, AES-256-GCM key-versioned (`v{keyId}:...`) read-only connection string to an external tenant PostgreSQL, MySQL, or SQL Server database. | `ExternalDb`, `DataSource` |
| **`Dataset`** | ชุดคำสั่งดึงข้อมูลรายงาน (SQL Query) | `Integration` | Parameterized read-only SQL query bound to a `DataConnection` (referenced by `DatasetAlias`) used for Pull or Hybrid report data binding. | `SqlTemplate`, `DataFetcher` |
| **`Document`** | เอกสาร/รายงานที่สร้างสำเร็จ (Aggregate Root) | `Rendering` | Persistent record of a generated document/report identified by `(TenantId, DocumentRef)` and owning immutable `DocumentVersion` file artifacts (`StorageKey`, `Sha256Hex`, `FileSizeBytes`). | `GeneratedFile`, `OutputArtifact` |
| **`DocumentJob`** | งานสร้างเอกสารแบบกลุ่ม/อะซิงโครนัส | `Rendering` | Asynchronous Pipeline C batch rendering job owning 1..500 `DocumentJobItem` rows, processed via `IDocumentJobQueue` with lease/heartbeat recovery. | `BatchTask`, `RenderQueueItem` |
| **`GenerationLog`** | บันทึกประวัติและหลักฐานการสร้างเอกสาร | `Rendering` | Immutable audit & telemetry record persisted atomically with document creation, recording caller identity, template version, duration, payload hash, and status. | `AuditEntry`, `RenderHistory` |
</ubiquitous_language_glossary>

---

## 2. Domain Aggregate Catalog, Database Schema Blueprint & Conversion Matrix

<aggregate_catalog_and_er_topology>

### 2.1 The 9 Mutable Aggregate Roots (+ 1 Append-Only Audit Entity) Across 5 Symmetric Modules
> **Important Scope Footnote (`StagedTemplate` is Ephemeral Redis-Only):** `StagedTemplate` (`smk:staged:{tenantId}:{stagedId}`) is an ephemeral 30-minute Redis cache model used during two-step template upload/scanning. It is **NOT** a persistent Domain Aggregate Root and MUST NEVER have a `staged_templates` table or EF Core `DbSet<StagedTemplate>` in PostgreSQL.

| Module | Aggregate Root / Root Entity | Child Entities (Mutated Strictly via Root) | Key Value Objects, JSONB Owned Types & Enums | Natural Unique Business Key |
|---|---|---|---|---|
| **`Tenancy`** | **`Tenant`** (`TenantId`) | None (`AllowedEgressCidrs` owned collection) | `TenantSlug`, `TenantQuota` (JSONB), `WebhookConfig` (JSONB), `TenantStatus` (`Active`, `Suspended`) | `uq_tenants_slug` (`slug`) |
| **`Identity`** | **`User`** (`UserId`) | `TenantMember` (`TenantId`, `TenantRole`) | `EmailAddress`, `SystemRole` (`SuperAdmin`, `User`), `TenantRole` (`Admin`, `Author`, `Viewer`) | `uq_users_email` (`email`) |
| **`Identity`** | **`ApiKey`** (`ApiKeyId`) | None | `ApiKeyPrefix`, `ApiKeyScope` (`ReadOnly`, `ReadWrite`) | `uq_api_keys_key_prefix` (`key_prefix`) |
| **`Authoring`** | **`Template`** (`TemplateId`) | `TemplateVersion` (`VersionNumber`) | `TemplateSlug`, `TemplateFormat` (`Html`, `Docx`, `Xlsx`), `RenderProfile` (JSONB), `DatasetBindings` (JSONB), `TemplateVersionStatus` | `uq_templates_tenant_id_slug` (`tenant_id, slug`) |
| **`Authoring`** | **`Font`** (`FontId`) | None | `FontFamilyName`, `Sha256Hash` | `uq_fonts_tenant_id_family_weight_style` |
| **`Integration`** | **`DataConnection`** (`DataConnectionId`) | None | `DatabaseProvider` (`PostgreSql`, `MySql`, `SqlServer`), `EncryptedSecret` | `uq_data_connections_tenant_id_name` |
| **`Integration`** | **`Dataset`** (`DatasetId`) | None | `DatasetAlias`, `CacheTtlSeconds` | `uq_datasets_tenant_id_alias` (`tenant_id, alias`) |
| **`Rendering`** | **`Document`** (`DocumentId`) | `DocumentVersion` (`VersionNumber`) | `OutputFormat` (`Pdf`, `Docx`, `Xlsx`, `Csv`, `Html`), `Sha256Hash` | `uq_documents_tenant_id_document_ref` |
| **`Rendering`** | **`DocumentJob`** (`DocumentJobId`) | `DocumentJobItem` (`ItemIndex`) | `DocumentJobStatus`, `DocumentJobItemStatus` | `pk_document_jobs` (+ `Idempotency-Key`) |
| **`Rendering`** | **`GenerationLog`** (`GenerationLogId`) | None (Append-only immutable entity) | `ExecutionPipeline` (`SyncSingle`, `AsyncBatch`), `Sha256Hash` | `pk_generation_logs` |

### 2.2 Mermaid Entity-Relationship (ER) Diagram (Zero Circular FKs)
```mermaid
erDiagram
    TENANT ||--o{ TENANT_MEMBER : "grants membership"
    USER ||--o{ TENANT_MEMBER : "belongs to"
    TENANT ||--o{ API_KEY : "authenticates M2M"
    TENANT ||--o{ TEMPLATE : "owns (stores scalar published_version_number)"
    TEMPLATE ||--|{ TEMPLATE_VERSION : "versions (v1..vN)"
    TENANT ||--o{ FONT : "registers"
    TENANT ||--o{ DATA_CONNECTION : "configures"
    DATA_CONNECTION ||--o{ DATASET : "executes via"
    TEMPLATE_VERSION }o--o{ DATASET : "binds via DatasetBindings JSONB"
    TENANT ||--o{ DOCUMENT : "stores"
    DOCUMENT ||--|{ DOCUMENT_VERSION : "revisions (v1..vN)"
    TENANT ||--o{ DOCUMENT_JOB : "enqueues"
    DOCUMENT_JOB ||--|{ DOCUMENT_JOB_ITEM : "contains 1..500 items"
    DOCUMENT_JOB_ITEM }o--o| DOCUMENT : "produces on success"
    TENANT ||--o{ GENERATION_LOG : "audits"
```

ZeroCircularForeignKeyAndSafeVersionSwitchLaw:
  Invariant: "`templates` MUST NEVER hold a `published_version_id` foreign key pointing to `template_versions.id` (which creates a circular FK), nor rely on a non-deferrable partial unique index on `template_versions.status` (which fails with `23505` when EF Core orders `UPDATE` statements by PK during version switches/rollbacks)."
  CanonicalDesign: "`templates` stores a scalar `published_version_number (int NULL)` (NOT a foreign key) alongside its optimistic concurrency token `version (bigint)`. `template_versions` holds `template_id` (`fk_template_versions_templates_template_id`), `version_number`, and `status` with `uq_template_versions_template_id_version_number`. Switching or rolling back versions updates `TemplateVersion.Status` and `Template.PublishedVersionNumber` atomically inside `Template.PublishVersion(...)` in a single `SaveChangesAsync()` pass."

### 2.3 Canonical PostgreSQL 17 Database Schema Blueprint (17 Tables: 15 Business + 2 Infrastructure)
All persistent tables use lowercase plural `snake_case`, UUIDv7 (`uuid`) primary keys, `timestamptz` timestamps, and `bigint` optimistic concurrency `version` tokens (ephemeral `StagedTemplate` lives strictly in Redis; pre-tenant bootstrap & queue claiming use `SECURITY DEFINER` functions `fn_resolve_api_key_by_prefix`, `fn_list_user_tenants`, and `fn_claim_next_document_job` per `03-system-design.md §3.2`):

| Table Name (`snake_case`) | Module | RLS Policy (`tenant_id`) | Key Columns & Types | Unique Constraints & Key Indexes |
|---|---|---|---|---|
| **`tenants`** | `Tenancy` | No (Root table) | `id (uuid)`, `slug (varchar(100))`, `name (varchar(200))`, `status (varchar(30))`, `quota (jsonb)`, `webhook_config (jsonb)`, `allowed_egress_cidrs (jsonb)`, `version (bigint)`, `created_at`, `updated_at` | `pk_tenants`, `uq_tenants_slug` |
| **`users`** | `Identity` | No (Global user) | `id (uuid)`, `email (varchar(256))`, `password_hash (varchar(200))`, `display_name (varchar(200))`, `system_role (varchar(30))`, `is_active (bool)`, `version (bigint)`, `created_at`, `updated_at` | `pk_users`, `uq_users_email` |
| **`refresh_tokens`** | `Identity` | No (Bound to `user_id`) | `id (uuid)`, `user_id (uuid FK)`, `token_hash (char(64))`, `family_id (uuid)`, `expires_at (timestamptz)`, `revoked_at (timestamptz NULL)`, `replaced_by_token_id (uuid NULL)`, `created_at` | `pk_refresh_tokens`, `uq_refresh_tokens_token_hash`, `ix_refresh_tokens_user_id_family_id` |
| **`tenant_members`** | `Identity` | **Yes (`FORCE RLS`)** | `tenant_id (uuid FK)`, `user_id (uuid FK)`, `tenant_role (varchar(30))`, `joined_at (timestamptz)` | `pk_tenant_members (tenant_id, user_id)`, `ix_tenant_members_user_id` |
| **`api_keys`** | `Identity` | **Yes (`FORCE RLS`)** | `id (uuid)`, `tenant_id (uuid FK)`, `name (varchar(200))`, `key_prefix (varchar(24))`, `secret_hmac_hash (varchar(128))`, `scope (varchar(30))`, `expires_at`, `revoked_at`, `version (bigint)`, `created_at` | `pk_api_keys`, `uq_api_keys_key_prefix`, `ix_api_keys_tenant_id` |
| **`templates`** | `Authoring` | **Yes (`FORCE RLS`)** | `id (uuid)`, `tenant_id (uuid FK)`, `slug (varchar(100))`, `name (varchar(200))`, `category (varchar(100))`, **`published_version_number (int NULL)`** *(Scalar pointer, NOT a foreign key)*, `is_active (bool)`, `version (bigint)`, `created_at`, `updated_at` | `pk_templates`, `uq_templates_tenant_id_slug` |
| **`template_versions`** | `Authoring` | **Yes (`FORCE RLS`)** | `id (uuid)`, `tenant_id (uuid FK)`, `template_id (uuid FK)`, `version_number (int)`, `format (varchar(20))`, `status (varchar(30))`, `storage_key (varchar(500))`, `sha256_hex (char(64))`, `variable_schema (jsonb)`, **`render_profile (jsonb)`**, **`dataset_bindings (jsonb)`**, `published_at`, `created_at` | `pk_template_versions`, `uq_template_versions_template_id_version_number`, `ix_template_versions_template_id_status` |
| **`fonts`** | `Authoring` | **Yes (`FORCE RLS`)** | `id (uuid)`, `tenant_id (uuid FK)`, `family_name (varchar(150))`, `weight (int)`, `style (varchar(20))`, `storage_key (varchar(500))`, `sha256_hex (char(64))`, `version (bigint)`, `created_at` | `pk_fonts`, `uq_fonts_tenant_id_family_weight_style` |
| **`data_connections`** | `Integration` | **Yes (`FORCE RLS`)** | `id (uuid)`, `tenant_id (uuid FK)`, `name (varchar(200))`, `provider (varchar(30))`, `encrypted_connection_string (text)` *(Format: `v{keyId}:{nonce}:{cipher}:{tag}`)*, `is_active (bool)`, `version (bigint)`, `created_at`, `updated_at` | `pk_data_connections`, `uq_data_connections_tenant_id_name` |
| **`datasets`** | `Integration` | **Yes (`FORCE RLS`)** | `id (uuid)`, `tenant_id (uuid FK)`, `data_connection_id (uuid FK)`, `alias (varchar(100))`, `name (varchar(200))`, `sql_query_template (text)`, `parameter_schema (jsonb)`, `cache_ttl_seconds (int)`, `version (bigint)`, `created_at`, `updated_at` | `pk_datasets`, `uq_datasets_tenant_id_alias` |
| **`documents`** | `Rendering` | **Yes (`FORCE RLS`)** | `id (uuid)`, `tenant_id (uuid FK)`, `document_ref (varchar(150))`, `template_id (uuid FK)`, `latest_version_number (int)`, `version (bigint)`, `created_at`, `updated_at` | `pk_documents`, `uq_documents_tenant_id_document_ref` |
| **`document_versions`** | `Rendering` | **Yes (`FORCE RLS`)** | `id (uuid)`, `tenant_id (uuid FK)`, `document_id (uuid FK)`, `version_number (int)`, `template_version_number (int)`, `output_format (varchar(20))`, `storage_key (varchar(500))`, `file_size_bytes (bigint)`, `sha256_hex (char(64))`, `created_at` | `pk_document_versions`, `uq_document_versions_document_id_version_number` |
| **`document_jobs`** | `Rendering` | **Yes (`FORCE RLS`)** | `id (uuid)`, `tenant_id (uuid FK)`, `template_id (uuid FK)`, `template_version_number (int)`, `output_format (varchar(20))`, `status (varchar(30))`, `total_count (int)`, `succeeded_count (int)`, `failed_count (int)`, `bundle_as_zip (bool)`, `archive_storage_key (varchar(500) NULL)`, `manifest_storage_key (varchar(500) NULL)`, `cancel_requested (bool)`, `attempt_count (int)`, `next_available_at`, `lease_owner`, `lease_expires_at`, `version (bigint)`, `created_at`, `completed_at` | `pk_document_jobs`, `ix_document_jobs_status_next_available_at_lease_expires_at` |
| **`document_job_items`** | `Rendering` | **Yes (`FORCE RLS`)** | `id (uuid)`, `tenant_id (uuid FK)`, `document_job_id (uuid FK)`, `item_index (int)`, `document_ref (varchar(150))`, `variables_json (jsonb)`, `status (varchar(30))`, `document_id (uuid NULL)`, `error_code (varchar(80) NULL)`, `error_detail (text NULL)`, `render_duration_ms (int NULL)`, `updated_at` | `pk_document_job_items`, `uq_document_job_items_job_id_item_index` |
| **`generation_logs`** | `Rendering` | **Yes (`FORCE RLS`)** | `id (uuid)`, `tenant_id (uuid FK)`, `document_id (uuid NULL)`, `document_job_id (uuid NULL)`, `template_slug (varchar(100))`, `template_version_number (int)`, `pipeline (varchar(30))`, `output_format (varchar(20))`, `status (varchar(30))`, `caller_identity (varchar(150))`, `payload_sha256_hex (char(64))`, **`inline_payload_json (jsonb NULL)`** *(`<= 16 KB`)*, **`payload_storage_key (varchar(500) NULL)`** *(`> 16 KB` in MinIO)*, `render_duration_ms (int)`, `error_code (varchar(80) NULL)`, `created_at` | `pk_generation_logs`, `ix_generation_logs_tenant_id_created_at` |
| **`idempotency_records`** | `Infrastructure` | **Yes (`FORCE RLS`)** | `id (uuid)`, `tenant_id (uuid FK)`, `credential_id (varchar(100))`, `idempotency_key (varchar(128))`, `payload_fingerprint (char(64))`, `status (varchar(30))`, **`locked_until (timestamptz)`**, `response_json (jsonb NULL)`, `created_at`, `expires_at` | `pk_idempotency_records`, `uq_idempotency_records_tenant_id_credential_id_key`, `ix_idempotency_records_expires_at` |
| **`outbox_messages`** | `Infrastructure` | No (Worker relay) | `id (uuid)`, `tenant_id (uuid NULL)`, `event_type (varchar(250))`, `payload_json (jsonb)`, `trace_id (varchar(100) NULL)`, `attempt_count (int)`, `next_available_at`, `occurred_at`, `processed_at (timestamptz NULL)`, `error (text NULL)` | `pk_outbox_messages`, `ix_outbox_messages_unprocessed (next_available_at) WHERE processed_at IS NULL` |

### 2.4 Universal Input-to-Output Format Conversion & Hybrid Data-Binding Matrix
To match and exceed Carbone.io, `IDocumentSynthesizer` supports cross-format conversion and 3 data-binding modes:

| Source `TemplateFormat` | Permitted `OutputFormat` Targets | Execution Pipeline inside `IDocumentSynthesizer` |
|---|---|---|
| **`Html`** (Scriban + CSS3 Paged Media) | **`Pdf`**, **`Html`** | In-process `Scriban` AST evaluation (with `RenderProfile` page size, orientation, margins, header/footer) $\rightarrow$ Gotenberg Chromium microservice (`/forms/chromium/convert/html`). |
| **`Docx`** (Word OpenXML Template) | **`Docx`**, **`Pdf`** | In-process `OpenXml` AST tag binding (`HybridSpoolStream`) $\rightarrow$ return `.docx` directly, **OR** pipe populated `.docx` stream to Gotenberg LibreOffice microservice (`/forms/libreoffice/convert`) when `OutputFormat == Pdf`. |
| **`Xlsx`** (Excel ClosedXML Template) | **`Xlsx`**, **`Pdf`**, **`Csv`** | In-process `ClosedXml` table/formula expansion & auto-fit $\rightarrow$ return `.xlsx` directly, export first sheet to `.csv`, **OR** pipe populated `.xlsx` stream to Gotenberg LibreOffice microservice when `OutputFormat == Pdf`. |

HybridDataBindingModes:
  1_PushOnlyMode (Carbone-style): "Caller passes the complete `variables` JSON payload in the render request; zero external SQL queries executed."
  2_PullOnlyMode (BI Report Server-style): "Caller passes only query filter parameters (`datasetParams`); `IDataBindingEngine` executes the `DatasetBindings` configured on `TemplateVersion` via `IDatasetExecutionPort` (cached via `HybridCache`) to build the report data context."
  3_HybridMergeMode: "`IDataBindingEngine` merges the caller's `variables` JSON payload with the results of bound `Dataset` queries under `datasets.{alias}` before evaluating the template."
</aggregate_catalog_and_er_topology>

---

## 3. Core Business Invariants & Lifecycle State Machines

<invariants_and_state_machines>

### 3.1 `TemplateVersion` Lifecycle State Machine
- **States:** `Draft` $\rightarrow$ `Published` $\rightarrow$ `Archived`.
- **Two Creation Channels (`Direct Upload` vs. `StagedTemplate Commit`):**
  1. **Direct Upload (`POST /api/v1/templates` / `POST /api/v1/templates/{id}/versions`):** Accepts a multipart file stream directly (ideal for M2M / CI GitOps automation per `02-design-patterns.md` Pattern A1).
  2. **Two-Step Staged Authoring (`POST /api/v1/staged-templates` $\rightarrow$ Commit):** Portal authors upload a file to an ephemeral Redis `StagedTemplate` session (`30m` TTL) to inspect auto-extracted AST `{{ ... }}` tags and edit the inferred `VariableSchema` before committing it as a persistent `Draft` `TemplateVersion`.
- **Invariants:**
  1. **Immutable Published Content:** Once a `TemplateVersion` enters `Published` or `Archived`, its `StorageKey`, `TemplateFormat`, `VariableSchema`, `RenderProfile`, and `DatasetBindings` are **100% immutable**. Editing a published template requires creating a new `Draft` version (`VersionNumber = max + 1`).
  2. **Single Active Published Version (`PublishedVersionNumber` Synchronization):** Publishing version $N$ transitions any previously `Published` version $M$ on the same `Template` to `Archived`, sets `template.PublishedVersionNumber = N`, increments `template.Version++`, and emits `TemplatePublishedDomainEvent` (evicting `HybridCache` key `smk:tpl:pub:{tenantId}:{slug}`).
  3. **Rollback Semantics:** Rolling back to a historical `Archived` version transitions the current `Published` version to `Archived`, promotes the target historical version back to `Published`, and updates `template.PublishedVersionNumber = targetVersionNumber` (incrementing `Template.Version++`).
  4. **Document Revisioning (`Document` $\rightarrow$ `DocumentVersion`):** Generating a document with an existing `(TenantId, DocumentRef)` when `AllowRevision = true` appends a new immutable `DocumentVersion` (`VersionNumber = max + 1`) to the existing `Document` aggregate; when `AllowRevision = false` (default), it throws `ConflictException` (`409 DUPLICATE_DOCUMENT_REF`).

```mermaid
stateDiagram-v2
    [*] --> Draft : CreateTemplate / AddDraftVersion
    Draft --> Draft : UpdateDraftContent / UpdateSchema / UpdateRenderProfile
    Draft --> Published : PublishVersion (sets Template.PublishedVersionNumber = N)
    Published --> Archived : Superseded by newer PublishedVersion / Deactivate
    Archived --> Published : RollbackToVersion (sets Template.PublishedVersionNumber = target)
```

### 3.2 `DocumentJob` Lifecycle State Machine
- **States:** `Queued` $\rightarrow$ `Running` $\rightarrow$ `Succeeded` | `PartiallySucceeded` | `Failed` | `Canceled`.
- **Invariants:**
  1. **Lease Recovery:** If a worker pod crashes while a job is `Running`, its lease expires (`lease_expires_at < NOW()`) and the next worker reclaims the job (`Running -> Running` with incremented `AttemptCount` up to `MaxAttempts = 3`).
  2. **Cooperative Cancellation (`:cancel`):** Calling `POST /api/v1/document-jobs/{id}:cancel` transitions a `Queued` job immediately to `Canceled`, or sets `CancelRequested = true` on a `Running` job so the worker aborts remaining `Queued` items on its next heartbeat and transitions to `Canceled`.
  3. **Selective Retry (`:retry`):** Calling `POST /api/v1/document-jobs/{id}:retry` is valid strictly when `Status` is `Failed` or `PartiallySucceeded`. It resets only the **failed** `DocumentJobItem` rows back to `Queued` (preserving already-succeeded items!) and transitions the parent job back to `Queued`.

```mermaid
stateDiagram-v2
    [*] --> Queued : POST /api/v1/document-jobs
    Queued --> Running : Worker claims lease (FOR UPDATE SKIP LOCKED)
    Queued --> Canceled : POST :cancel
    Running --> Queued : Transient infra fault (Attempt < 3, backoff)
    Running --> Canceled : CancelRequested detected by worker
    Running --> Succeeded : All items Succeeded (FailedCount == 0)
    Running --> PartiallySucceeded : SucceededCount > 0 AND FailedCount > 0
    Running --> Failed : SucceededCount == 0 OR MaxAttempts exhausted
    PartiallySucceeded --> Queued : POST :retry (re-queues Failed items only)
    Failed --> Queued : POST :retry
```
</invariants_and_state_machines>

---

## 4. Batch `DocumentJob` Partial Failure, Item Isolation & Archive Manifest Contract

<batch_partial_failure_contract>
BatchExecutionRules:
  1_ItemLevelFaultIsolation:
    Rule: "Each `DocumentJobItem` (`ItemIndex: 0..N-1`) executes inside an isolated item try/catch boundary. A deterministic failure on Item #k (e.g., `422 SCHEMA_VALIDATION_FAILED`) MUST NEVER abort Items #k+1..N-1."
    ItemOutcomeRecording:
      - "On Item Success: Persist `Document` + `GenerationLog`, set `item.MarkSucceeded(documentId, storageKey, sha256Hex, fileSizeBytes, durationMs)`, and increment `job.SucceededCount`."
      - "On Item Failure: Persist failed `GenerationLog`, set `item.MarkFailed(errorCode, safeErrorDetail, durationMs)`, and increment `job.FailedCount`."
  2_TerminalJobStatusResolution:
    Rule: "Once all items reach a terminal state (`Succeeded` or `Failed`), the parent `DocumentJob` status resolves deterministically:"
    Matrix:
      - "`SucceededCount == TotalCount` (`FailedCount == 0`) -> `DocumentJobStatus.Succeeded`"
      - "`SucceededCount > 0 && FailedCount > 0` -> `DocumentJobStatus.PartiallySucceeded`"
      - "`SucceededCount == 0` (`FailedCount == TotalCount`) -> `DocumentJobStatus.Failed`"
  3_BatchZipArchiveAndManifestContract:
    Rule: "Whenever a job finishes in `Succeeded` OR `PartiallySucceeded` (and `BundleAsZip = true`), the worker streams all succeeded item files into `tenants/{tenantId}/jobs/{jobId}/archive.zip` alongside `manifest.json`."
    ManifestSchema (`tenants/{tenantId}/jobs/{jobId}/manifest.json` & included at root of `archive.zip`):

```json
{
  "jobId": "0195f3f0-1000-7000-8000-000000000500",
  "tenantId": "0195f3e0-7c1a-7000-8000-000000000001",
  "status": "PartiallySucceeded",
  "totalCount": 3,
  "succeededCount": 2,
  "failedCount": 1,
  "completedAt": "2026-11-28T03:30:00Z",
  "succeededItems": [
    {
      "itemIndex": 0,
      "documentRef": "RPT-2026-0001",
      "documentId": "0195f3f0-2001-7000-8000-000000000601",
      "archiveEntryPath": "RPT-2026-0001.pdf",
      "fileSizeBytes": 48210,
      "sha256Hex": "a8f5c2d901e4b3c8a7d6e5f40123456789abcdef0123456789abcdef01234567"
    },
    {
      "itemIndex": 2,
      "documentRef": "RPT-2026-0003",
      "documentId": "0195f3f0-2003-7000-8000-000000000603",
      "archiveEntryPath": "RPT-2026-0003.pdf",
      "fileSizeBytes": 51040,
      "sha256Hex": "b9e6d3c812f5a4b9c8e7f6a51234567890bcdefa1234567890bcdefa12345678"
    }
  ],
  "failedItems": [
    {
      "itemIndex": 1,
      "documentRef": "RPT-2026-0002",
      "errorCode": "SCHEMA_VALIDATION_FAILED",
      "errorDetail": "Missing required property at '/variables/customer/taxId'."
    }
  ]
}
```
</batch_partial_failure_contract>

---

## 5. Variable Resolution Policy, Universal Report Filters & Multi-Locale / Thai Typography

<template_variable_and_typography_specs>

### 5.1 Two-Stage Missing, Null & Empty Template Variable Resolution Contract
To prevent both **silent author typos producing blank documents/reports** and **optional `null` fields crashing valid renders**, `IDataBindingEngine` enforces a two-stage resolution contract:

| Resolution Stage | Scenario | Deterministic System Behavior | Error Code & HTTP Status (If Rejected) |
|---|---|---|---|
| **Stage 1: Publish-Time Static AST Audit** (`POST /templates/{id}:publish`) | Template source (HTML / DOCX / XLSX) references a variable path `{{ customer.citty }}` that is **not declared** in `TemplateVersion.VariableSchema` (or bound `DatasetBindings` output columns). | **Reject Publish Immediately:** Static AST parser compares all extracted template variable paths against `VariableSchema.properties` and bound dataset schemas. | `422 Unprocessable Entity` (`UNDECLARED_TEMPLATE_VARIABLE`, pointer: `/variableSchema`) |
| **Stage 2A: Render-Time Required Variable Missing or `null`** | Variable is listed in `VariableSchema.required` (and not `nullable: true`), and caller payload omits it or sends `null`. | **Reject Render Fast:** Fails JSON Schema Draft 2020-12 pre-render validation before invoking rendering engines. | `422 Unprocessable Entity` (`SCHEMA_VALIDATION_FAILED`, pointer: `/variables/{path}`) |
| **Stage 2B: Render-Time Optional / Nullable Variable Missing or `null`** | Variable is declared in `VariableSchema.properties` as optional (not in `required`) or `type: ["string", "null"]`, and caller omits it or sends `null` / `""`. | **Coalesce Cleanly (Zero Crash):**<br>1. If `VariableSchema` defines a `"default"` value, inject the default.<br>2. If the template uses an explicit pipe filter (`{{ middle_name \| default: "-" }}`), apply the filter value.<br>3. Otherwise, render as empty string `""` (or skip optional conditional blocks `{{ if middle_name }}...{{ end }}`). | Succeeds (`200` / `201` / `202`) |
| **Stage 2C: Stateless Preview (Pipeline B) Ad-Hoc Variable** | During live preview (`POST /documents/preview`) before a schema is locked, template accesses an undefined root variable. | Keep `Scriban.TemplateContext.StrictVariables = true` for undeclared roots not present in the preview payload or schema skeleton so authors see immediate typo feedback. | `422 Unprocessable Entity` (`UNDEFINED_VARIABLE_IN_PREVIEW`) |

### 5.2 Universal Report Formatting, Aggregation & Media Pipe Filters (Carbone-Parity Standard)
`IDataBindingEngine` exposes a unified, 100% deterministic filter library across HTML (`Scriban`), Word (`OpenXML`), and Excel (`ClosedXML`):

| Filter Category | Built-In Functions / Pipe Filters | Canonical Usage & Behavior |
|---|---|---|
| **Tabular Report Aggregations** | `sum(prop)`, `avg(prop)`, `min(prop)`, `max(prop)`, `count()`, `group_by(prop)` | `{{ items \| sum: "lineTotal" \| format_currency: "USD" }}` — computes `decimal`-accurate subtotals and grand totals without floating-point drift. |
| **Multi-Locale Dates & Numbers** | `format_date(pattern, locale?, tz?)`, `format_number(decimals?, locale?)`, `format_currency(currencyCode, locale?)` | Converts UTC `DateTimeOffset` to target `RenderProfile.DefaultTimeZone` and formats using `CultureInfo.GetCultureInfo(locale)` (e.g., `en-US`, `th-TH`, `ja-JP`, `de-DE`). |
| **Currency-to-Words (`BahtText` & Multi-Locale)** | `number_to_words(locale?)`, `baht_text()` | Converts `decimal` amounts into legal wording: `baht_text(1250.50)` $\rightarrow$ `"หนึ่งพันสองร้อยห้าสิบบาทห้าสิบสตางค์"`, `number_to_words(1250.50, "en-US")` $\rightarrow$ `"One Thousand Two Hundred Fifty and 50/100"`. |
| **Inline Barcodes, QR Codes & Media** | `qrcode(sizePx?)`, `barcode(symbology, width?, height?)` | Generates inline vector SVG / PNG data URIs in memory (`QRCode`, `Code128`, `EAN13`, `PDF417`) with zero external network calls. |

### 5.3 Multi-Locale & Thai Enterprise Typography Specification
To guarantee pixel-accurate international and Thai document/report rendering across Gotenberg, OpenXML, and ClosedXML:

| Dimension | Mandatory Technical Standard | Architectural Rationale |
|---|---|---|
| **1. Unicode `NFC` Normalization** | Normalize all incoming string variables and template text using `text.Normalize(NormalizationForm.FormC)` inside `IDataBindingEngine` before rendering. | Prevents decomposed combining sequences (such as Thai Sara Am `\u0E4D\u0E32` vs `\u0E33` or accented Latin characters) that cause **floating/overlapping tone marks (สระลอย / วรรณยุกต์ทับซ้อน)**. |
| **2. Built-In Google Fonts Default + Custom MinIO Fonts** | Pre-bundle open-source Google Fonts (`Sarabun` as system default, `Noto Sans Thai`, `Noto Serif Thai`, `IBM Plex Sans Thai`, `Noto Sans`, `Noto Sans CJK`) inside Gotenberg/Worker container images (`/usr/share/fonts/truetype/`). Tenant custom fonts (`Font` aggregate) uploaded to MinIO (`tenants/{tenantId}/fonts/{fontId}/{slug}.{ext}`) are cached locally by `Sha256Hex` and injected via `@font-face`. | Guarantees fast offline rendering inside the zero-egress Gotenberg network while allowing tenants to upload proprietary brand fonts into MinIO. |
| **3. Thai Word-Breaking & Line-Height CSS** | When `RenderProfile.DefaultLocale` is `th-TH` (or text contains Thai Unicode `\u0E00..\u0E7F`), set `<html lang="th">` and CSS: `line-height: 1.45; word-break: normal; overflow-wrap: break-word; letter-spacing: normal !important; font-kerning: normal;`. | `lang="th"` activates Chromium's ICU Thai dictionary word boundary analyzer. **Non-zero `letter-spacing` is prohibited** on Thai script because it detaches combining vowels and breaks `ำ` ligatures. |
| **4. Flexible Page Setup, Landscape Reports & Running Headers/Footers** | Honor `RenderProfile` page dimensions (`A4`, `A3`, `Letter`, `Legal`, or custom `WidthMm x HeightMm`), orientation (`Portrait` or `Landscape` for wide tabular reports), margins (`MarginsMm`), and native Chromium `HeaderHtml` / `FooterHtml` (`pageNumber` / `totalPages`) + `thead { display: table-header-group; }` for multi-page table header repetition. | Supports everything from 80mm thermal receipts and barcode labels to 50-page landscape financial ledger reports without clipping top tone marks or table headers. |
</template_variable_and_typography_specs>

---

## 6. AI Domain Modeling Guardrails

<ai_domain_guardrails>
# Explicit guardrails reinforcing Sections 1–5 against domain modeling, state machine, conversion, and typography bugs.

Trap1_ReintroducingCompanyProjectOrBreakGlassEntities:
  Symptom: "Creating or referencing `Company`, `Project`, `ProjectId`, `BreakGlassGrant`, or `TemplateDraft` in any entity, DTO, or migration."
  WhyBad: "Violates the locked Single-Level `Tenant` ubiquitous language (Section 1.1) and reintroduces retired legacy complexity."
  Guardrail: "Use `Tenant` (`TenantId`), direct audited `SuperAdmin` support access, and `StagedTemplate` (for temporary Redis upload sessions) across 100% of the codebase."

Trap2_AddingPublishedVersionForeignKeyOrPartialUniqueIndexTrap:
  Symptom: "Adding a `PublishedVersionId` FK on `Template` pointing to `TemplateVersion.Id`, or failing to update `Template.PublishedVersionNumber` (`int?` scalar) when switching published versions."
  WhyBad: "A foreign key creates a circular FK dependency requiring double-save hacks, while a non-deferrable partial unique index fails on EF Core `UPDATE` ordering during version rollbacks (violates Section 2.2 `ZeroCircularForeignKeyAndSafeVersionSwitchLaw`)."
  Guardrail: "Store scalar `int? PublishedVersionNumber` on `Template` and synchronize it inside `Template.PublishVersion(...)` / `RollbackToVersion(...)` alongside `TemplateVersion.Status`."

Trap3_MutatingPublishedTemplateVersionInPlace:
  Symptom: "Overwriting `StorageKey`, `VariableSchema`, or `RenderProfile` on an already-`Published` `TemplateVersion` row."
  WhyBad: "Destroys historical audit reproducibility for documents already generated against that version number (violates Section 3.1 Invariant 1)."
  Guardrail: "Treat `Published` and `Archived` versions as immutable. Create a new `Draft` `TemplateVersion` (`VersionNumber = max + 1`) for content, schema, or profile modifications."

Trap4_BlockingDocxOrXlsxTemplatesFromOutputtingPdf:
  Symptom: "Rejecting a render request when `TemplateFormat` is `Docx` or `Xlsx` and requested `OutputFormat` is `Pdf`."
  WhyBad: "Breaks Carbone-parity cross-format conversion where business authors design in Word/Excel and generate PDFs (violates Section 2.4)."
  Guardrail: "Implement the Two-Stage Office-to-PDF pipeline in `IDocumentSynthesizer`: bind data via OpenXML/ClosedXML into a `HybridSpoolStream`, then pipe the populated Office stream to Gotenberg's LibreOffice `/forms/libreoffice/convert` endpoint."

Trap5_AbortingEntireBatchJobOrReRunningSucceededItemsOnRetry:
  Symptom: "Failing an entire batch `DocumentJob` when 1 item fails validation, or resetting already-`Succeeded` items back to `Queued` on `POST :retry`."
  WhyBad: "Throws away valid rendered documents or duplicates work on retry (violates Sections 3.2 & 4)."
  Guardrail: "Isolate each `DocumentJobItem` in its own try/catch, resolve mixed jobs to `PartiallySucceeded` with `archive.zip` + `manifest.json`, and re-queue strictly `Failed` items on `:retry`."

Trap6_CrashesOnOptionalNullVariablesOrSilentPublishTypos:
  Symptom: "Throwing an exception when an optional JSON variable is `null`, or allowing a template with undeclared `{{ typo_var }}` tags to be published."
  WhyBad: "Either breaks valid M2M calls with optional fields or produces blank documents in production (violates Section 5.1)."
  Guardrail: "Verify all template AST tags against `VariableSchema` at publish time (`422` on mismatch), fail-fast on missing `required` fields at render time, and coalesce optional `null` fields cleanly to schema default or `\"\"`."

Trap7_BrokenThaiToneMarksOrRuntimeGoogleFontFetch:
  Symptom: "Passing unnormalized strings to rendering engines, applying non-zero `letter-spacing` to Thai text, or linking remote `https://fonts.googleapis.com` inside templates."
  WhyBad: "Produces floating Thai tone marks (สระลอย/วรรณยุกต์ซ้อน) or fails inside the zero-egress Gotenberg network (violates Section 5.3)."
  Guardrail: "Always normalize strings to Unicode `NFC` (`NormalizationForm.FormC`), use the pre-bundled container Google Fonts (`Sarabun`, `Noto Sans Thai`) or MinIO-uploaded tenant `Font` assets, and keep `letter-spacing: normal` on Thai script."
</ai_domain_guardrails>
