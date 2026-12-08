# Domain Model, 18-Table PostgreSQL 17 Schema & Lifecycle Contracts

<scope>
DocumentId: contract-domain-model-and-schema
Role: Authoritative lookup SSoT for Ubiquitous Language (TH <-> EN), 3-tier Entity hierarchy, 9 Mutable Aggregates + 2 Append-Only Audit Entities, 18-table PostgreSQL 17 schema (with RLS access modes), zero-circular-FK versioning, lifecycle state diagrams, and Batch manifest JSON contract.
</scope>

---

## 1. Ubiquitous Language Dictionary (Thai <-> English)

| Canonical Term | Thai Meaning | Module | Precise Definition | Retired Terms (Banned) |
|---|---|---|---|---|
| `Tenant` | ผู้เช่าพื้นที่ระบบ | `Tenancy` | Single-level isolation boundary (`TenantId`, `Tenant-Id` header). | `Company`, `Project`, `Workspace` |
| `TenantQuota` / `WebhookConfig` | โควตาและการตั้งค่า Webhook | `Tenancy` | JSONB Value Objects on `Tenant`: limits/quotas and M2M `CallbackUrl` + key-versioned `EncryptedHmacSecret`. | `ProjectLimit`, `CompanyPlan` |
| `User` / `TenantMember` | ผู้ใช้พอร์ทัล / สมาชิกผู้เช่า | `Identity` | Global human account (`SystemRole`: `SuperAdmin`/`User`); `TenantMember` maps `(TenantId, UserId, TenantRole)`. | `Account`, `BreakGlassGrant` |
| `ApiKey` | กุญแจเชื่อมต่อ M2M | `Identity` | Tenant-scoped credential (`smk_live_{12charPrefix}_{secret}`), stored as HMAC-SHA256 with `ReadOnly`/`ReadWrite` scope. | `ClientToken`, `ServiceAccountKey` |
| `StagedTemplate` | ไฟล์แม่แบบพักชั่วคราว | `Authoring` | **Ephemeral 30m Redis-only** upload/AST-scan session (`smk:staged:{tenantId}:{stagedId}`). Never a PG table. | `TemplateDraft`, `TempUpload` |
| `Template` / `TemplateVersion` | แม่แบบเอกสาร / รุ่นแม่แบบ | `Authoring` | Logical definition `(TenantId, TemplateSlug)` holding scalar `PublishedVersionNumber (int?)` and append-only versions (`Html`/`Docx`/`Xlsx`). | `DocumentTemplate`, `TemplateRevision` |
| `RenderProfile` | โปรไฟล์หน้ากระดาษ/ภาษา | `Authoring` | JSONB on `TemplateVersion` (overridable per render call): `PageSize`, `Orientation`, `MarginsMm`, `HeaderHtml`/`FooterHtml`, `DefaultLocale`, `DefaultTimeZone`. | `PageSettings`, `PrintConfig` |
| `Font` | ฟอนต์ผู้เช่า | `Authoring` | Custom `.ttf`/`.otf`/`.woff2` (`Slug`, `FileExt`) stored in MinIO and cached locally by `Sha256Hex` alongside pre-bundled Google Fonts. | `TypefaceFile`, `CustomFontAsset` |
| `DataConnection` / `Dataset` | ฐานข้อมูลภายนอก / คำสั่ง SQL | `Integration` | SSRF-guarded encrypted external DB (`PostgreSql`/`MySql`/`SqlServer`) and parameterized read-only SQL query (`DatasetAlias`). | `ExternalDb`, `SqlTemplate` |
| `Document` / `DocumentVersion` | เอกสารที่สร้างสำเร็จ | `Rendering` | Persistent generated artifact `(TenantId, DocumentRef)` owning immutable versions (`StorageKey`, `Sha256Hex`, `FileSizeBytes`). | `GeneratedFile`, `OutputArtifact` |
| `DocumentJob` / `DocumentJobItem` | งานสร้างเอกสารแบบกลุ่ม | `Rendering` | Async Pipeline C batch (1..500 items), leased via `SKIP LOCKED`, isolated per item (`PartiallySucceeded` capable). | `BatchTask`, `RenderQueueItem` |
| `GenerationLog` / `AuditLog` | บันทึกสร้างเอกสาร / บันทึกแก้ไขระบบ | `Rendering` / `Tenancy` | `GenerationLog`: immutable render telemetry + 16 KB tiered payload. `AuditLog`: immutable record of every state mutation (including `SuperAdmin` cross-tenant support & Control-Plane actions) stamped with `CallerIdentity`. | `AuditEntry`, `RenderHistory` |

---

## 2. 3-Tier Domain Entity Hierarchy & Aggregate Catalog

To align C# base classes 1:1 with PostgreSQL columns (zero phantom `version`/`updated_at` columns on immutable or join rows):
- **`AggregateRoot<TId>` (`: Entity<TId>, IHaveDomainEvents, IConcurrencyAware`):** Has `Id`, `Version` (`.IsConcurrencyToken()`), `CreatedAt`, `UpdatedAt`, `DomainEvents`. Used by all **9 Mutable Aggregates** below.
- **`Entity<TId>`:** Has `Id`, `CreatedAt` only (no `Version`, no `UpdatedAt`). Used by immutable child/audit records (`TemplateVersion`, `DocumentVersion`, `GenerationLog`, `AuditLog`) and child items (`DocumentJobItem` adds `UpdatedAt`).
- **Join Entity (`TenantMember`):** Composite key `(TenantId, UserId)` + `TenantRole` + `JoinedAt`; does not inherit `Entity<TId>` (mutated strictly via `User`).

| Module | Root (`AggregateRoot<TId>` unless noted) | Child Entities (Mutated via Root) | Key VOs / JSONB / Enums | Natural Unique Key |
|---|---|---|---|---|
| `Tenancy` | `Tenant` (`TenantId`) | None (`AllowedEgressCidrs` JSONB) | `TenantSlug`, `TenantQuota`, `WebhookConfig`, `TenantStatus` (`Active`/`Suspended`) | `uq_tenants_slug` |
| `Tenancy` | `AuditLog` (`Entity<AuditLogId>`, Append-only) | None | `ActorType` (`SuperAdmin`/`User`/`ApiKey`/`System`) | `pk_audit_logs` |
| `Identity` | `User` (`UserId`) | `TenantMember` (join entity) | `EmailAddress`, `SystemRole`, `TenantRole` (`Admin`/`Author`/`Viewer`) | `uq_users_email` |
| `Identity` | `ApiKey` (`ApiKeyId`) | None | `ApiKeyPrefix`, `ApiKeyScope` (`ReadOnly`/`ReadWrite`) | `uq_api_keys_key_prefix` |
| `Authoring` | `Template` (`TemplateId`) | `TemplateVersion` (`Entity<Guid>`) | `TemplateSlug`, `TemplateFormat`, `RenderProfile`, `DatasetBindings`, `TemplateVersionStatus` | `uq_templates_tenant_id_slug` |
| `Authoring` | `Font` (`FontId`) | None | `FontFamilyName`, `FontSlug`, `Sha256Hash` | `uq_fonts_tenant_id_family_weight_style`, `uq_fonts_tenant_id_slug` |
| `Integration` | `DataConnection` (`DataConnectionId`) | None | `DatabaseProvider`, `EncryptedSecret` | `uq_data_connections_tenant_id_name` |
| `Integration` | `Dataset` (`DatasetId`) | None | `DatasetAlias`, `CacheTtlSeconds` | `uq_datasets_tenant_id_alias` |
| `Rendering` | `Document` (`DocumentId`) | `DocumentVersion` (`Entity<Guid>`) | `OutputFormat` (`Pdf`/`Docx`/`Xlsx`/`Csv`/`Html`), `Sha256Hash` | `uq_documents_tenant_id_document_ref` |
| `Rendering` | `DocumentJob` (`DocumentJobId`) | `DocumentJobItem` (`Entity<Guid>`) | `DocumentJobStatus`, `DocumentJobItemStatus` | `pk_document_jobs` |
| `Rendering` | `GenerationLog` (`Entity<GenerationLogId>`, Append-only) | None | `ExecutionPipeline` (`SyncSingle`/`AsyncBatch`), `Sha256Hash` | `pk_generation_logs` |

---

## 3. Canonical 18-Table PostgreSQL 17 Schema Blueprint

All tables use plural `snake_case`, UUIDv7 (`uuid`) PKs, and `timestamptz`.
**Zero-Circular-FK Law:** `templates.published_version_number (int NULL)` is a scalar pointer (NEVER a foreign key to `template_versions.id`, and NEVER guarded by a non-deferrable partial unique index on `status` that breaks EF Core rollback `UPDATE` ordering).

| Table (`snake_case`) | Base / Module | RLS Mode | Key Columns | Key Constraints / Indexes |
|---|---|---|---|---|
| `tenants` | `AggregateRoot` / `Tenancy` | Global | `id`, `slug`, `name`, `status`, `quota (jsonb)`, `webhook_config (jsonb)`, `allowed_egress_cidrs (jsonb)`, `version`, `created_at`, `updated_at` | `pk_tenants`, `uq_tenants_slug` |
| `audit_logs` | `Entity` / `Tenancy` | `FORCE RLS` (tenant match OR `app.is_control_plane = 'true'`; `REVOKE UPDATE, DELETE`) | `id`, `tenant_id (uuid NULL)`, `actor_id (uuid NULL)`, `actor_type (varchar(20))`, `caller_identity (varchar(150))`, `action (varchar(80))`, `resource_type (varchar(60))`, `resource_id (varchar(100))`, `trace_id (varchar(100))`, `metadata_json (jsonb NULL)`, `created_at` | `pk_audit_logs`, `ix_audit_logs_tenant_id_created_at`, `ix_audit_logs_caller_identity_created_at` |
| `users` | `AggregateRoot` / `Identity` | Global | `id`, `email`, `password_hash`, `display_name`, `system_role`, `is_active`, `version`, `created_at`, `updated_at` | `pk_users`, `uq_users_email` |
| `refresh_tokens` | `Infra` / `Identity` | Global | `id`, `user_id (FK)`, `family_id (uuid)`, `token_hash (char(64))`, `expires_at`, `revoked_at`, `replaced_by_id (FK NULL)`, `created_at` | `pk_refresh_tokens`, `uq_refresh_tokens_token_hash`, `ix_refresh_tokens_family_id` |
| `tenant_members` | Join / `Identity` | `FORCE RLS` + `fn_list_user_memberships` | `tenant_id (FK)`, `user_id (FK)`, `tenant_role`, `joined_at` | `pk_tenant_members (tenant_id, user_id)`, `ix_tenant_members_user_id` |
| `api_keys` | `AggregateRoot` / `Identity` | `FORCE RLS` + `fn_resolve_api_key_by_prefix` | `id`, `tenant_id (FK)`, `name`, `key_prefix`, `secret_hmac_hash`, `scope`, `expires_at`, `revoked_at`, `version`, `created_at`, `updated_at` | `pk_api_keys`, `uq_api_keys_key_prefix`, `ix_api_keys_tenant_id` |
| `templates` | `AggregateRoot` / `Authoring` | `FORCE RLS` | `id`, `tenant_id (FK)`, `slug`, `name`, `category (varchar(100) NULL)`, `published_version_number (int NULL)`, `is_active`, `version`, `created_at`, `updated_at` | `pk_templates`, `uq_templates_tenant_id_slug` |
| `template_versions` | `Entity` / `Authoring` | `FORCE RLS` | `id`, `tenant_id (FK)`, `template_id (FK)`, `version_number`, `format`, `status`, `storage_key`, `sha256_hex`, `variable_schema (jsonb)`, `render_profile (jsonb)`, `dataset_bindings (jsonb)`, `published_at`, `created_at` | `pk_template_versions`, `uq_template_versions_template_id_version_number`, `ix_template_versions_template_id_status` |
| `fonts` | `AggregateRoot` / `Authoring` | `FORCE RLS` | `id`, `tenant_id (FK)`, `slug (varchar(120))`, `file_ext (varchar(10))`, `family_name`, `weight`, `style`, `storage_key`, `sha256_hex`, `version`, `created_at`, `updated_at` | `pk_fonts`, `uq_fonts_tenant_id_family_weight_style`, `uq_fonts_tenant_id_slug` |
| `data_connections` | `AggregateRoot` / `Integration` | `FORCE RLS` | `id`, `tenant_id (FK)`, `name`, `provider`, `encrypted_connection_string (v{id}:...)`, `is_active`, `version`, `created_at`, `updated_at` | `pk_data_connections`, `uq_data_connections_tenant_id_name` |
| `datasets` | `AggregateRoot` / `Integration` | `FORCE RLS` | `id`, `tenant_id (FK)`, `data_connection_id (FK)`, `alias`, `name`, `sql_query_template`, `parameter_schema (jsonb)`, `cache_ttl_seconds`, `version`, `created_at`, `updated_at` | `pk_datasets`, `uq_datasets_tenant_id_alias` |
| `documents` | `AggregateRoot` / `Rendering` | `FORCE RLS` | `id`, `tenant_id (FK)`, `document_ref`, `template_id (FK)`, `latest_version_number`, `version`, `created_at`, `updated_at` | `pk_documents`, `uq_documents_tenant_id_document_ref` |
| `document_versions` | `Entity` / `Rendering` | `FORCE RLS` | `id`, `tenant_id (FK)`, `document_id (FK)`, `version_number`, `template_version_number`, `output_format`, `storage_key`, `file_size_bytes`, `sha256_hex`, `created_at` | `pk_document_versions`, `uq_document_versions_document_id_version_number` |
| `document_jobs` | `AggregateRoot` / `Rendering` | `FORCE RLS` + `fn_claim_next_document_job` | `id`, `tenant_id (FK)`, `template_id (FK)`, `template_version_number`, `output_format`, `status`, `total_count`, `succeeded_count`, `failed_count`, `bundle_as_zip`, `archive_storage_key`, `manifest_storage_key`, `cancel_requested`, `attempt_count`, `next_available_at`, `lease_owner`, `lease_expires_at`, `version`, `created_at`, `updated_at`, `completed_at` | `pk_document_jobs`, `ix_document_jobs_status_next_available_at_lease_expires_at` |
| `document_job_items` | `Entity` / `Rendering` | `FORCE RLS` | `id`, `tenant_id (FK)`, `document_job_id (FK)`, `item_index`, `document_ref`, `variables_json (jsonb)`, `status`, `document_id (NULL)`, `error_code`, `error_detail`, `render_duration_ms`, `created_at`, `updated_at` | `pk_document_job_items`, `uq_document_job_items_job_id_item_index` |
| `generation_logs` | `Entity` / `Rendering` | `FORCE RLS` | `id`, `tenant_id (FK)`, `document_id (NULL)`, `document_job_id (NULL)`, `template_slug`, `template_version_number`, `pipeline`, `output_format`, `status`, `caller_identity`, `payload_sha256_hex`, `payload_size_bytes`, `payload_inline_json (jsonb NULL)`, `payload_storage_key (NULL)`, `render_duration_ms`, `error_code`, `created_at` | `pk_generation_logs`, `ix_generation_logs_tenant_id_created_at`, `ck_generation_logs_payload_storage` |
| `idempotency_records` | `Infra` | `FORCE RLS` | `id`, `tenant_id (FK)`, `credential_id`, `idempotency_key`, `payload_fingerprint (char(64))`, `status`, `locked_until (timestamptz)`, `response_json (jsonb NULL)`, `created_at`, `expires_at` | `pk_idempotency_records`, `uq_idempotency_records_tenant_id_credential_id_key`, `ix_idempotency_records_expires_at` |
| `outbox_messages` | `Infra` | Global (Worker) | `id`, `tenant_id (NULL)`, `event_type`, `payload_json (jsonb)`, `trace_id`, `attempt_count`, `next_available_at`, `occurred_at`, `processed_at`, `error` | `pk_outbox_messages`, `ix_outbox_messages_unprocessed` (`WHERE processed_at IS NULL`) |

```mermaid
erDiagram
    TENANT ||--o{ TENANT_MEMBER : has
    TENANT ||--o{ AUDIT_LOG : records
    USER ||--o{ TENANT_MEMBER : joins
    USER ||--o{ REFRESH_TOKEN : rotates
    TENANT ||--o{ API_KEY : issues
    TENANT ||--o{ TEMPLATE : owns
    TEMPLATE ||--|{ TEMPLATE_VERSION : versions
    TENANT ||--o{ FONT : registers
    TENANT ||--o{ DATA_CONNECTION : configures
    DATA_CONNECTION ||--o{ DATASET : queries
    TENANT ||--o{ DOCUMENT : stores
    DOCUMENT ||--|{ DOCUMENT_VERSION : revisions
    TENANT ||--o{ DOCUMENT_JOB : enqueues
    DOCUMENT_JOB ||--|{ DOCUMENT_JOB_ITEM : contains
    TENANT ||--o{ GENERATION_LOG : audits
```

---

## 4. Lifecycle State Machines & Batch Manifest Contract

- **Two Authoring Channels:** (1) **Direct Upload** (`POST /api/v1/templates` or `/versions`) for M2M/CI GitOps; (2) **Two-Step Staged Commit** (`POST /api/v1/staged-templates` -> inspect AST tags/schema in 30m Redis session -> `POST /api/v1/staged-templates/{id}:commit` as `Draft`). `Published`/`Archived` versions are **100% immutable**.
- **`Document` Revisioning:** Duplicate `(TenantId, DocumentRef)` appends `DocumentVersion` (`max + 1`) when `AllowRevision = true`; otherwise throws `ConflictException` (`409 DUPLICATE_DOCUMENT_REF`).
- **Pipeline C Batch Invariants:** Each batch requires distinct `DocumentRef` values (case-insensitive -> `422` on duplicate), writes collision-proof `archiveEntryPath` (`{itemIndex:D4}_{sanitizedRef}.{ext}`), commits DB checkpoints **per item** (`< 5 ms` tx), and clears `archive_storage_key`/`manifest_storage_key` on `:retry` (blocking archive download with `409` until terminal `Succeeded`/`PartiallySucceeded`).

```mermaid
stateDiagram-v2
    [*] --> Draft : CreateTemplate / CommitStaged / AddDraftVersion
    Draft --> Draft : UpdateDraft / Schema / RenderProfile
    Draft --> Published : PublishVersion (sets PublishedVersionNumber = N)
    Published --> Archived : Superseded / Deactivate
    Archived --> Published : RollbackToVersion (sets PublishedVersionNumber = target)
```

```mermaid
stateDiagram-v2
    [*] --> Queued : POST /api/v1/document-jobs
    Queued --> Running : fn_claim_next_document_job (SKIP LOCKED)
    Queued --> Canceled : POST :cancel
    Running --> Queued : Transient fault (Attempt < 3, backoff)
    Running --> Canceled : CancelRequested detected on heartbeat
    Running --> Succeeded : FailedCount == 0
    Running --> PartiallySucceeded : SucceededCount > 0 AND FailedCount > 0
    Running --> Failed : SucceededCount == 0 OR MaxAttempts exhausted
    PartiallySucceeded --> Queued : POST :retry (Failed items only)
    Failed --> Queued : POST :retry
```

### Batch `manifest.json` Schema (Root of `archive.zip` & `tenants/{tenantId}/jobs/{jobId}/manifest.json`)
```json
{
  "jobId": "0195f3f0-1000-7000-8000-000000000500",
  "tenantId": "0195f3e0-7c1a-7000-8000-000000000001",
  "status": "PartiallySucceeded",
  "totalCount": 3, "succeededCount": 2, "failedCount": 1,
  "completedAt": "2026-11-28T03:30:00Z",
  "succeededItems": [
    {
      "itemIndex": 0, "documentRef": "RPT-2026-0001",
      "documentId": "0195f3f0-2001-7000-8000-000000000601",
      "archiveEntryPath": "0000_RPT-2026-0001.pdf", "fileSizeBytes": 48210, "sha256Hex": "a8f5...67"
    }
  ],
  "failedItems": [
    {
      "itemIndex": 1, "documentRef": "RPT-2026-0002",
      "errorCode": "SCHEMA_VALIDATION_FAILED",
      "errorDetail": "Missing required property at '/variables/customer/taxId'."
    }
  ]
}
```
