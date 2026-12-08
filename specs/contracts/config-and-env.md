# System Topology, Configuration, Bootstrap Seeder, Storage Keys & DB Naming

<scope>
DocumentId: contract-config-and-env
Role: Authoritative lookup SSoT for C4 container & network isolation topology, `IOptions<T>` <-> `.env.example` / `docker-compose.v2.yml` env vars, initial SuperAdmin bootstrap contract, key-versioned encryption, MinIO object keys, and PostgreSQL identifier naming.
</scope>

---

## 1. C4 Container Topology & Network Security Zones

```mermaid
flowchart LR
    M2M["M2M Caller (ApiKey + Tenant-Id)"] -->|"/api/v1/*"| Api["SmkDoc.Api (:8080, N Replicas)"]
    Browser["Portal Browser (HttpOnly Cookie)"] -->|"/api/proxy/v1/*"| Portal["Support Portal BFF (Next.js 15 :3001)"]
    Portal -->|"/api/v1/* (Bearer JWT + Tenant-Id)"| Api

    subgraph BackendNet["backend-net (Internal Only)"]
        Api --> Pg[("PostgreSQL 17\nRLS + document_jobs + outbox + idempotency + audit_logs")]
        Api --> Redis[("Redis 7\nFusionCache Backplane + RateLimit + StagedTemplate")]
        Api --> Minio[("MinIO S3\nTemplates, Fonts, Docs, ZIP, Audit >16KB")]
        Worker["SmkDoc.Worker (N Replicas)"] --> Pg
        Worker --> Redis
        Worker --> Minio
    end

    subgraph GotenbergNet["gotenberg-net (Internal, Zero Outbound Egress)"]
        Gotenberg["Gotenberg 8 (Chromium JS-off + LibreOffice)"]
    end

    Api --> Gotenberg
    Worker --> Gotenberg
    Api -.->|"SSRF IP-Pinned Read-Only SQL"| TenantDb[("External Tenant DBs")]
    Worker -.->|"SSRF IP-Pinned SQL / Signed Webhook / SMTP"| Ext["Tenant DBs / Webhooks / Email"]
```

- **Network Invariants:** (1) PostgreSQL, Redis, MinIO, and Gotenberg are NEVER exposed to public ingress; (2) `gotenberg-net` has `internal: true` (zero outbound internet egress) with `--chromium-disable-javascript=true` and `--chromium-deny-private-ips=true`; (3) External Tenant DB and Webhook egress MUST pass `IConnectionHostValidator` with IP pinning.

---

## 2. `IOptions<T>` <-> Environment Variable Master Catalog

Every backend subsystem binds a `sealed class {Subsystem}Options` (`public const string SectionName`) with DataAnnotations and `.ValidateDataAnnotations().ValidateOnStart()`. Env vars use `__` as section separator.

| `IOptions<T>` Class | Section | Canonical Environment Variables | Secret? | Validation / Default |
|---|---|---|---|---|
| `PostgresOptions` | `ConnectionStrings` | `ConnectionStrings__DefaultConnection`<br>`ConnectionStrings__MigratorConnection` | Yes | `DefaultConnection` connects as `smk_app` (`NOBYPASSRLS`); `MigratorConnection` (`smk_migrator`) for migrations & CLI seeder only. |
| `RedisOptions` | `Redis` | `Redis__ConnectionString`<br>`Redis__InstanceName` | Yes | Required; `InstanceName` default `"smk:"` (used by FusionCache L2 + Pub/Sub backplane + Rate Limiter). |
| `MinioOptions` | `Minio` | `Minio__Endpoint`, `Minio__AccessKey`, `Minio__SecretKey`, `Minio__BucketName`, `Minio__UseSsl` | Yes | All required; `BucketName` default `"smk-artifacts"`. Never expose internal `minio:9000` URL externally. |
| `GotenbergOptions` | `Gotenberg` | `Gotenberg__BaseUrl`, `Gotenberg__MaxConcurrentRenders`, `Gotenberg__TimeoutSeconds` | No | `[Url]` required; `MaxConcurrentRenders` `1..32` (default `4`); `TimeoutSeconds` `5..120` (default `30`). |
| `EncryptionOptions` | `Security:Encryption` | `Security__Encryption__ActiveKeyId`<br>`Security__Encryption__KeyRing__v1` | Yes | Required; each key in `KeyRing` is 32-byte Base64 (AES-256-GCM). |
| `AuthOptions` | `Security:Auth` | `Security__Auth__ApiKeyHmacPepper`, `Security__Auth__JwtSigningKey`, `Security__Auth__JwtIssuer`, `Security__Auth__JwtAudience`, `Security__Auth__AccessTokenMinutes`, `Security__Auth__RefreshTokenDays` | Yes | `ApiKeyHmacPepper` & `JwtSigningKey` `>= 32` random bytes (Base64); Access default `15`, Refresh default `7`. |
| `EgressPolicyOptions` | `Security:Egress` | `Security__Egress__AllowPrivateNetworkInDev`<br>`Security__Egress__MaxDatasetRows` | No | `AllowPrivateNetworkInDev` default `false` in Production; `MaxDatasetRows` `1..10000` (default `10000`). |
| `SmtpOptions` | `Notifications:Smtp` | `Notifications__Smtp__Enabled`, `Host`, `Port`, `Username`, `Password`, `FromAddress` | Yes | Credentials required when `Enabled=true`. |
| `WorkerOptions` | `Worker` | `Worker__EnabledRoles`, `Worker__MaxConcurrentJobs`, `Worker__LeaseDurationSeconds` | No | Roles: `BatchJobProcessor,OutboxRelay,RetentionCleanup`; `MaxConcurrentJobs` default `4`; `LeaseDurationSeconds` default `60`. |
| `BootstrapOptions` | `Bootstrap` (Seeder CLI only) | `Bootstrap__AdminEmail`, `Bootstrap__AdminPassword`, `Bootstrap__AdminDisplayName` | Yes | Consumed strictly by isolated migration/seed job on empty DB; never bound by Production API startup. |
| **Portal BFF (`frontend-v2`)** | Next.js Server | `API_INTERNAL_URL`, `AUTH_SECRET`, `AUTH_TRUST_HOST`, `AUTH_COOKIE_SECURE` | Yes | Server-only (NEVER prefix with `NEXT_PUBLIC_`). `AUTH_SECRET` `>= 32` bytes; `AUTH_COOKIE_SECURE` defaults `true` in Production HTTPS (`false` allowed strictly on local HTTP dev). |

---

## 3. Secret Hygiene, Key-Versioned Encryption & Initial Bootstrap Contract

- **Zero Hardcoded Fallback Secrets:** Initialize secret properties in `*Options` to `string.Empty` with `[Required, MinLength(32)]`. Never put fallback secrets in `src/` or `appsettings.json`. If missing during dev/test, **HALT and ask the user**.
- **At-Rest Secret Format (`DataConnection.EncryptedConnectionString`, `Tenant.WebhookConfig.EncryptedHmacSecret`):**
  - Canonical format: `v{keyId}:{nonceBase64}:{cipherBase64}:{tagBase64}` (AES-256-GCM). Zero-downtime rotation decrypts historical rows via `KeyRing[keyId]` and encrypts new writes via `KeyRing[ActiveKeyId]`.
- **Empty-Database Initial Bootstrap Contract:**
  - Execute as an isolated deployment step (never auto-seeding credentials inside `SmkDoc.Api` startup): `dotnet run --project backend-v2/src/SmkDoc.Migrator -- --migrate --seed-admin`.
  - Idempotent behavior: checks `SELECT EXISTS (SELECT 1 FROM users WHERE system_role = 'SuperAdmin')`; only if `false`, inserts the initial `SuperAdmin` hashed with BCrypt cost `12` from `Bootstrap__AdminEmail` / `Bootstrap__AdminPassword` and logs an `audit_logs` entry (`ActorType.System`). No standing hardcoded Master M2M API Key exists; tenant API keys are provisioned via Control/Data Plane after login.

---

## 4. MinIO S3 Object Storage Keys & PostgreSQL Naming

### 4.1 MinIO Canonical Object Keys (Lowercase Hyphenated UUIDv7 `D` Format)
| Artifact | Bucket Constant (`smk-artifacts`) | Canonical Object Key Pattern | Retention |
|---|---|---|---|
| Template Sources | `StorageBuckets.Templates` | `tenants/{tenantId}/templates/{templateId}/{versionId}/template.{ext}` | Permanent (UUIDv7 `versionId` eliminates concurrent upload overwrite races) |
| Rendered Documents | `StorageBuckets.Documents` | `tenants/{tenantId}/documents/{yyyy}/{MM}/{documentId}/{versionId}.{ext}` | Purged per tenant retention policy (UUIDv7 `versionId` preserves immutable revisions) |
| Batch ZIP & Manifest | `StorageBuckets.Jobs` | `tenants/{tenantId}/jobs/{jobId}/archive.zip`<br>`tenants/{tenantId}/jobs/{jobId}/manifest.json` | Purged per job retention policy |
| Custom Fonts | `StorageBuckets.Fonts` | `tenants/{tenantId}/fonts/{fontId}/{slug}.{ext}` (`fonts.slug`, `fonts.file_ext`) | Cached locally at `/tmp/smk-font-cache/{sha256Hex}.{ext}` |
| Audit Payloads (`> 16 KB`) | `StorageBuckets.AuditPayloads` | `tenants/{tenantId}/audit-payloads/{yyyy}/{MM}/{logId}.json.gz` | Purged per tenant PDPA retention window |

### 4.2 PostgreSQL 17 Identifier Conventions (`.UseSnakeCaseNamingConvention()`)
| Object | Pattern | Canonical Example | Rule |
|---|---|---|---|
| Tables | Plural `snake_case` | `template_versions`, `audit_logs` | Never singular or quoted `"PascalCase"`. |
| Columns | Singular `snake_case` | `tenant_id`, `is_active`, `created_at` | FKs `{singular}_id`; bools `is_`/`has_`/`can_`; timestamps `_at` (`timestamptz`). |
| PK / FK / Check | `pk_{t}` / `fk_{t}_{ref}_{col}` / `ck_{t}_{name}` | `fk_template_versions_templates_template_id` | Explicit `OnDelete` (`Restrict` default; never accidental `Cascade` on audit/docs). |
| Unique / Index | `uq_{t}_{cols}` / `ix_{t}_{cols}` | `uq_templates_tenant_id_slug` | Deterministic `uq_*` names required for `UnitOfWork` `23505` -> `409` mapping; lead tenant indexes with `tenant_id`. |
