# 03 — System Design, Security RBAC, Distributed Mechanics & Execution Pipelines

<context_scope>
DocumentId: 03-system-design
Role: Authoritative SSoT for non-functional requirements (NFRs), C4 container topology, multi-tenant authentication & RBAC policy matrix, transaction and memory boundaries, Redis HybridCache strategy, idempotency and selective concurrency mechanics, pluggable queue/outbox & notification architecture, observability, the 3 document pipelines, and ADR governance.
PriorityOrder:
  1_UniversalStandard: NFR latency/memory/payload budgets, C4 Context & Container topology, network isolation zones, and ACID transaction boundary laws.
  2_SystemAndToolingStandard: Dual-channel authentication & RBAC policies, Spool-Before-Commit mechanics, .NET 10 HybridCache (L1+L2 Redis), Atomic Idempotency & Collaborative Concurrency, Pluggable Queue/Outbox & Notification ports (PostgreSQL default, RabbitMQ/Kafka ready), Key-Versioned Encryption, and OpenTelemetry/Health Checks.
  3_DomainWorkflowApplication: End-to-end execution flows for Pipelines A, B, and C, ADR governance criteria & catalog index, and AI system design guardrails.
DoNotDuplicateHere:
  - Clean Architecture layer rules & solution folder layout -> see `01-architecture.md`
  - Layer tactical pattern catalog, MediatR Behavior AST skeletons, & DI lifetime table -> see `02-design-patterns.md`
  - Exception-to-HTTP status mapping & Polly retry configuration -> see `04-error-handling.md`
  - REST URL naming, response JSON envelopes, & Git conventions -> see `06-conventions.md`
</context_scope>

---

## 1. Non-Functional Requirements (NFRs) & Resource Budgets

<nfr_and_resource_budgets>
ServiceLevelObjectives:
| Metric / Dimension | Target Threshold / Hard Limit | Architectural Enforcement Mechanism |
|---|---|---|
| **Pipeline A (Sync Generation) Latency** | $P95 \le 1,500\text{ ms}$, $P99 \le 3,000\text{ ms}$ (1–10 page document) | `HybridCache` template manifest + pooled streaming + Gotenberg Chromium warm pool |
| **Pipeline B (Stateless Preview) Latency** | $P95 \le 800\text{ ms}$ | Ephemeral stream directly from Gotenberg to HTTP response (zero DB/MinIO I/O) |
| **Pipeline C (Async Job Enqueue) Latency** | $P95 \le 50\text{ ms}$ (`202 Accepted`) | Single `IDocumentJobQueue.EnqueueAsync` transaction + immediate `Location` return |
| **Database Transaction Hold Duration** | $\le 5\text{ ms}$ per transaction ($P99 \le 15\text{ ms}$) | **Spool-Before-Commit**: zero external HTTP/S3/Render I/O inside DB transactions |
| **In-Memory Stream Buffer Ceiling** | $65,536\text{ bytes}$ ($64\text{ KB}$) per stream in RAM | `ArrayPool<byte>.Shared` + `HybridSpoolStream` (spills $> 64\text{ KB}$ to temp disk) |
| **Max Template Upload File Size** | $20\text{ MB}$ compressed; $\le 50\text{ MB}$ uncompressed (Zip-bomb guard) | Enforced at ingress & `DocxSecurityScanner` before MinIO upload |
| **Max JSON Request Payload / Batch Size** | $5\text{ MB}$ JSON payload; $\le 500$ items per `DocumentJob` | Kestrel `MaxRequestBodySize` + FluentValidation command rules |
| **Platform Availability Target** | $\ge 99.9\%$ for M2M Data Plane | Stateless N-replica API/Worker pods + Redis Fail-Open fallback to PostgreSQL |
</nfr_and_resource_budgets>

---

## 2. C4 System Topology & Network Security Zones

<c4_system_topology>

### 2.1 C4 Level 1 — System Context Diagram
```mermaid
flowchart LR
    M2M["External ERP / CRM / Billing\n(M2M Automated Systems)"] -->|"HTTPS: Authorization ApiKey\n+ Tenant-Id + Idempotency-Key"| Platform["SMK Document Platform\n(smk-doc-server)"]
    Authors["Template Designers & App Support\n(Web Browser)"] -->|"HTTPS: Portal Session"| Platform
    Platform -->|"SSRF-Guarded Read-Only SQL\n(Tenant-Approved CIDRs)"| TenantDb[("External Tenant Databases\n(Postgres / MySQL / SQL Server)")]
    Platform -->|"Signed HTTPS Webhook\n& SMTP/API Email"| Notify["Tenant Webhooks & Email (SMTP/SES)"]
```

### 2.2 C4 Level 2 — Container Topology & Network Isolation
```mermaid
flowchart LR
    subgraph Edge["Public / Ingress Edge"]
        M2M["M2M Caller"]
        Browser["Portal Browser"]
    end

    subgraph AppTier["Stateless Application Tier (backend-net)"]
        Portal["Support Portal BFF\n(Next.js 15 :3001)"]
        Api["SmkDoc.Api\n(.NET 10 Web API :8080, N Replicas)"]
        Worker["SmkDoc.Worker\n(.NET 10 Background Host, N Replicas)"]
    end

    subgraph DataTier["Stateful Backing Services (backend-net, Internal Only)"]
        Pg[("PostgreSQL 17\nBusiness Data + RLS + document_jobs\n+ outbox_messages + idempotency_records")]
        Redis[("Redis 7\nL2 HybridCache + Rate Limits\n+ StagedTemplate + In-Flight Locks")]
        Minio[("MinIO S3\nTemplates + Fonts + Rendered Outputs\n+ Batch ZIP Archives")]
    end

    subgraph IsolatedRender["Isolated Render Zone (gotenberg-net, Zero Outbound Egress)"]
        Gotenberg["Gotenberg 8 Cluster\n(Headless Chromium, JS Disabled)"]
    end

    M2M -->|"ApiKey + Tenant-Id"| Api
    Browser -->|"HttpOnly Cookie"| Portal
    Portal -->|"/api/proxy/* (Bearer JWT + Tenant-Id)"| Api
    Api -->|"SQL (smk_app RLS role)"| Pg
    Api -->|"L2 Cache & Rate Limit"| Redis
    Api -->|"S3 Stream"| Minio
    Api -->|"Internal HTTP Render"| Gotenberg
    Worker -->|"IDocumentJobQueue / IEventBus"| Pg
    Worker -->|"Cache Invalidation"| Redis
    Worker -->|"S3 Stream & Purge"| Minio
    Worker -->|"Internal HTTP Render"| Gotenberg
```

NetworkZoneInvariants:
  1_BackingServicesInternalOnly: "PostgreSQL, Redis, MinIO, and Gotenberg are NEVER exposed directly to public ingress."
  2_GotenbergZeroEgress: "Gotenberg runs inside an internal network (`gotenberg-net`) with `--chromium-disable-javascript=true` and `--chromium-deny-private-ips=true` so untrusted HTML templates cannot trigger SSRF."
  3_ControlledTenantDbAndWebhookEgress: "Outbound connections from `SmkDoc.Api` or `SmkDoc.Worker` to external tenant databases or webhook URLs must pass `IConnectionHostValidator` (DNS resolution, IPv4-mapped IPv6 normalization, platform deny-list CIDR check, tenant allow-list CIDR check, and IP pinning)."
</c4_system_topology>

---

## 3. Dual-Channel Authentication, Key Rotation & RBAC Architecture

<security_and_rbac_architecture>
IngressAuthenticationChannels:
  ChannelA_M2MApiKey:
    HeaderFormat: "`Authorization: ApiKey smk_live_{12charPrefix}_{secret}` + `Tenant-Id: {uuid}`"
    Verification: "Lookup key by `keyPrefix` (cached in `HybridCache`), verify `HMACSHA256(secret, pepper)` using `CryptographicOperations.FixedTimeEquals`, and confirm `key.TenantId == headerTenantId` (mismatch returns `400 TENANT_CONTEXT_MISMATCH`)."
    Scopes:
      - "`ReadOnly`: Permitted ONLY on `GET`, `HEAD`, and stateless preview/validation `POST` endpoints (`/preview`, `/validate`, `/validate-payload`). State-mutating requests return `403 INSUFFICIENT_KEY_SCOPE`."
      - "`ReadWrite`: Permitted on Data-Plane generation, job, template, and dataset endpoints for the bound `TenantId`."
  ChannelB_PortalBearerJwt:
    HeaderFormat: "`Authorization: Bearer <JWT>` (injected by Next.js BFF `/api/proxy/*` from `HttpOnly; Secure; SameSite=Strict` cookie) + `Tenant-Id: {uuid}` (on Data Plane)"
    PasswordAndTokenLifecycle:
      PasswordHashing: "Hash user passwords using **BCrypt (`workFactor = 12`)** (or Argon2id). Plaintext or unsalted SHA hashes are forbidden."
      TokenRotationAndReuseDetection: "Access JWT TTL is `15 minutes`. Refresh Tokens (`refresh_tokens` table, `7 days` TTL) are stored strictly as SHA-256 hashes (`token_hash`) grouped by `family_id`. Every `/api/v1/auth/refresh` call rotates the token inside the same `family_id` and sets `replaced_by_token_id`. If an already-rotated token is presented again (**Token Reuse Detection**), immediately revoke all tokens in that `family_id` and force re-authentication (`401`)."
    SystemRoles:
      - "`SuperAdmin`: Full access to Control Plane (`/api/v1/management/**`). May also switch into any active `Tenant-Id` workspace on the Data Plane for operational support; all mutations performed by `SuperAdmin` are audited under their `CallerIdentity`."
      - "`User`: Standard portal account. Blocked from Control Plane (`403`). On Data Plane, requires an active `TenantMember` mapping for the requested `Tenant-Id` (non-member or unknown `Tenant-Id` returns `404 NOT_FOUND` for anti-enumeration)."

KeyVersionedEnvelopeEncryption:
  Standard: "All encrypted at-rest secrets (such as `DataConnection` connection strings encrypted with AES-256-GCM) MUST store a key-version prefix: `v{keyId}:{nonceBase64}:{cipherBase64}:{tagBase64}`."
  RotationCapability: "Enables zero-downtime key rotation: the encryption adapter decrypts historical records using the `v{keyId}` key from the configured key ring while encrypting all new writes with the current primary key version."

### 3.1 Role-Based Access Control (RBAC) & Authorization Policies Matrix
| Policy Constant (`AuthorizationPolicies`) | Plane | Permitted Portal Roles (`SystemRole` / `TenantRole`) | Permitted M2M `ApiKeyScope` | Governed Endpoints & Capabilities |
|---|---|---|---|---|
| **`RequireSuperAdmin`** | Control Plane | `SystemRole.SuperAdmin` only | **None** (M2M keys forbidden) | `/api/v1/management/**` (Tenants lifecycle, quotas, egress CIDRs, system administration) |
| **`RequireTenantAdmin`** | Data Plane | `TenantRole.Admin`, `SystemRole.SuperAdmin` | **None** (Portal Admin only) | `/api/v1/data-connections/**`, `/api/v1/api-keys/**`, `/api/v1/users/**`, `/api/v1/logs/{id}/payload` |
| **`CanManageTemplates`** | Data Plane | `TenantRole.Admin`, `TenantRole.Author`, `SystemRole.SuperAdmin` | `ApiKeyScope.ReadWrite` | `POST/PUT/DELETE /api/v1/templates/**`, `/api/v1/staged-templates/**`, `/api/v1/fonts/**` |
| **`CanManageDatasets`** | Data Plane | `TenantRole.Admin`, `TenantRole.Author`, `SystemRole.SuperAdmin` | `ApiKeyScope.ReadWrite` | `POST/PUT/DELETE /api/v1/datasets/**` |
| **`CanGenerateDocuments`** | Data Plane | `TenantRole.Admin`, `TenantRole.Author`, `TenantRole.Viewer`, `SystemRole.SuperAdmin` | `ApiKeyScope.ReadWrite` (`ReadOnly` allowed strictly for `GET` and stateless `/preview` & `/validate`) | `/api/v1/documents/**`, `/api/v1/document-jobs/**`, `GET /api/v1/templates/**`, `GET /api/v1/logs/**` |

### 3.2 EF Core 10 $\leftrightarrow$ PostgreSQL 17 Row-Level Security (RLS) Handshake Contract
To enforce defense-in-depth multi-tenant isolation across both EF Core LINQ queries and raw Dapper read queries without leaking session state across pooled Npgsql connections:
1. **Layer 1 — EF Core Global Query Filter:** Every `IMustHaveTenant` entity configures `.HasQueryFilter(e => e.TenantId == dbContext.CurrentTenantId)` so accidental unfiltered LINQ queries automatically append `WHERE tenant_id = @tenantId`.
2. **Layer 2 — PostgreSQL 17 RLS Connection Interceptor (`TenantRlsConnectionInterceptor : DbConnectionInterceptor`):**
   - **On `ConnectionOpenedAsync`:** Reads `ITenantContext` from the current request/worker scope and executes parameterized `SELECT set_config('app.current_tenant_id', @tenantId, false);` (setting `""` when on Control Plane without ambient tenant).
   - **On `ConnectionClosingAsync` (and Npgsql Pool Return):** Resets `SELECT set_config('app.current_tenant_id', '', false);` so a pooled physical connection NEVER retains a previous request's tenant context.
3. **Layer 3 — PostgreSQL Table RLS Policy (`FORCE ROW LEVEL SECURITY`) & `SECURITY DEFINER` Bootstrap Functions:**
   - All tenant-owned tables enable `ALTER TABLE {table} ENABLE ROW LEVEL SECURITY; ALTER TABLE {table} FORCE ROW LEVEL SECURITY;` with policy:
     `USING (tenant_id = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid)`
   - The application connects strictly as non-superuser role `smk_app` (`NOSUPERUSER NOBYPASSRLS`), guaranteeing that any direct query executed on the Data Plane without a valid `app.current_tenant_id` returns `0` rows (fail-closed).
   - **Pre-Tenant Bootstrap & Cross-Tenant Queue Claiming (`SECURITY DEFINER` Functions):** Because `api_keys` lookup (before knowing if `Tenant-Id` matches), `tenant_members` workspace listing (at login before selecting a tenant), and `document_jobs` worker claiming (across all tenants before knowing the job's `TenantId`) execute **before** `app.current_tenant_id` can be bound, PostgreSQL migrations define 3 narrow `SECURITY DEFINER` functions owned by migration role `smk_owner` (with `SET search_path = public, pg_temp` and `REVOKE ALL FROM PUBLIC; GRANT EXECUTE TO smk_app;`):
     1. `fn_resolve_api_key_by_prefix(p_key_prefix varchar)` $\rightarrow$ returns the key record for `p_key_prefix` so middleware can verify HMAC and distinguish `401 UNAUTHORIZED` from `400 TENANT_CONTEXT_MISMATCH`.
     2. `fn_list_user_tenants(p_user_id uuid)` $\rightarrow$ returns the user's active `(tenant_id, tenant_role, tenant_status)` memberships.
     3. `fn_claim_next_document_job(p_worker_id text, p_lease_seconds int)` $\rightarrow$ atomically claims the next due `document_jobs` row via `FOR UPDATE SKIP LOCKED` and returns `(job_id, tenant_id)` so `DocumentJobWorker` can immediately open `ITenantScope.BeginTenant(tenantId, ...)`.
</security_and_rbac_architecture>

---

## 4. Transaction Boundaries & Bounded Memory Spooling (`Spool-Before-Commit`)

<transaction_and_memory_mechanics>
CoreLaws:
  ShortTransactionLaw: "A PostgreSQL transaction must NEVER span external network I/O (Gotenberg rendering, MinIO uploads, or external Tenant SQL queries). All external I/O executes before `IUnitOfWork.CommitAsync(ct)`."
  BoundedSpoolingLaw: "Rendered document streams must spool through `HybridSpoolStream` (renting a 64 KB buffer from `ArrayPool<byte>.Shared` in RAM and spilling to a temporary `FileOptions.DeleteOnClose` disk file only when payload exceeds 64 KB), computing exact `FileSizeBytes` and incremental `SHA-256` in a single pass."
  CompensatingOrphanCleanup: "If `IUnitOfWork.CommitAsync(ct)` fails after a file was uploaded to MinIO, the orchestrator must immediately issue a best-effort compensating delete to MinIO so orphan objects do not accumulate."

```mermaid
sequenceDiagram
    participant Handler as CommandHandler / Synthesizer
    participant Gotenberg as Gotenberg 8
    participant Spool as HybridSpoolStream (64KB RAM / Temp Disk)
    participant Minio as MinIO S3
    participant Pg as PostgreSQL (IUnitOfWork)

    Handler->>Gotenberg: 1. Render stream (ResponseHeadersRead)
    Gotenberg-->>Spool: 2. Stream chunks (64KB pooled buffer + incremental SHA-256)
    Spool->>Minio: 3. Rewind & stream upload to MinIO (outside DB tx)
    Handler->>Pg: 4. CommitAsync (< 5ms): Document + GenerationLog + Idempotency + Outbox
    alt DB Commit Fails
        Handler->>Minio: 5. Compensating DeleteAsync(storageKey)
    end
```
</transaction_and_memory_mechanics>

---

## 5. Multi-Tier Caching Strategy (`.NET 10 HybridCache` + Redis 7)

<caching_strategy>
ArchitecturalRules:
  ZeroSystemOfRecordInRedis: "Redis 7 is strictly an ephemeral performance and coordination layer. No durable business state or completed idempotency record may exist solely in Redis."
  InfrastructureEncapsulation: "`HybridCache` is consumed inside `SmkDoc.Infrastructure` adapters implementing `SmkDoc.Application` read ports (`IPublishedTemplateReader`, `ITenantStatusReader`, `IDatasetExecutionPort`). `SmkDoc.Application` never references Redis or caching SDKs directly."
  StampedeProtectionStandard: "All read-through caches must use .NET 10 `HybridCache` (L1 in-process memory + L2 Redis) so concurrent cache misses for the same key coalesce into a single database fetch."
  CrossPodInvalidationAndZeroStaleAuth:
    SecurityKeysDisableLocalCache: "Because .NET 10 `HybridCache` does not have a built-in L1 backplane, authentication and tenant status lookups (`smk:auth:key:{keyPrefix}` and `smk:tenant:status:{tenantId}`) MUST pass `HybridCacheEntryFlags.DisableLocalCache` (L2 Redis only, `< 0.5ms` latency) so API key revocations and tenant suspensions take effect across all API pods in `0ms` with zero stale L1 RAM window."
    PubSubL1EvictionForTemplatesAndFonts: "For L1-cached rendering manifests (`smk:tpl:pub:{tenantId}:{slug}` and `smk:font:cat:{tenantId}`), the Outbox invalidation handler calls `hybridCache.RemoveAsync(key, ct)` AND publishes the key to Redis Pub/Sub channel `smk:cache:evict` so all API and Worker pods immediately evict their local L1 entry."

### 5.1 Standardized Redis Key Namespace, TTL & Failure Mode Matrix
| Cache Domain | Canonical Key Pattern | Backing Mechanism | L1 TTL (RAM) | L2 TTL (Redis) | Eviction Trigger | Redis Outage Failure Mode |
|---|---|---|---|---|---|---|
| **1. API Key & Tenant Auth** | `smk:auth:key:{keyPrefix}`<br>`smk:tenant:status:{tenantId}` | `HybridCache` (`DisableLocalCache`) | **Disabled (`0s`)** | `10 min` | Outbox: `ApiKeyRevoked` / `TenantSuspended` | **Fail-Open to DB:** Query PostgreSQL directly |
| **2. Published Template Manifest** | `smk:tpl:pub:{tenantId}:{slug}` | `HybridCache` + Pub/Sub `smk:cache:evict` | `5 min` | `24 hours` | Outbox + Pub/Sub: `TemplatePublished` / `Deactivated` | **Fail-Open to DB:** Load from PostgreSQL |
| **3. Font Catalog Metadata** | `smk:font:cat:{tenantId}` | `HybridCache` + Pub/Sub `smk:cache:evict` | `10 min` | `24 hours` | Outbox + Pub/Sub: `FontRegistered` | **Fail-Open to DB:** Load from PostgreSQL |
| **4. External Dataset Results** | `smk:ds:{tenantId}:{datasetId}:{sha256Params}` | `HybridCache` | `30 sec` | `Dataset.CacheTtlSeconds` (`60s–3600s`) | Manual dataset update / TTL expiry | **Fail-Open to Source:** Execute SQL on tenant DB |
| **5. `StagedTemplate` Upload** | `smk:staged:{tenantId}:{stagedId}` | `IDistributedCache` (Redis only) | None | `30 min` (Sliding) | Consumed on `CommitStagedTemplate` or TTL | **Fail-Fast (`503`):** Portal upload requires Redis |
| **6. Distributed Rate Limit** | `smk:rl:{policy}:{partitionKey}` | Redis Lua Fixed/Sliding Window | None | Window (`10s–60s`) | Window expiration | **Fail-Open (Log Warning):** Allow traffic |
</caching_strategy>

---

## 6. Idempotency & Selective Two-Phase Optimistic Concurrency

<idempotency_and_concurrency_mechanics>

### 6.1 Atomic 2-Phase Idempotency Protocol (`IdempotencyBehavior` + `locked_until` Lease)
- **Scope:** Mandatory on state-creating M2M POST operations (`POST /api/v1/documents` -> `GenerateDocumentCommand`, and `POST /api/v1/document-jobs` -> `CreateDocumentJobCommand`) via the `Idempotency-Key` header.
- **Composite Uniqueness Key & Crash-Recovery Lease:** `(tenant_id, credential_id, idempotency_key)` in PostgreSQL `idempotency_records` with a `locked_until` (`NOW() + 60s`) in-flight lease and 24-hour retention TTL:
  - **Phase 1 (Acquire Lease or Reclaim Expired Lease — Tx 1):** Executes `INSERT ... VALUES (..., status = 'InProgress', locked_until = NOW() + INTERVAL '60 seconds') ON CONFLICT (tenant_id, credential_id, idempotency_key) DO UPDATE SET locked_until = NOW() + INTERVAL '60 seconds' WHERE idempotency_records.status = 'InProgress' AND idempotency_records.locked_until < NOW()`. If a pod crashes mid-render, retries after 60s automatically reclaim the expired lease instead of being locked out for 24 hours.
  - **Phase 2 (Atomic Completion in `IUnitOfWork.CommitAsync` — Tx 2):** The `IdempotencyRecord` transition to `Status = Completed` (with serialized `response_json`) is enlisted in the **exact same `AppDbContext` (`IUnitOfWork.CommitAsync`) transaction** that commits `Document`, `GenerationLog`, and `OutboxMessage`—eliminating 3-transaction split-brain.

```mermaid
sequenceDiagram
    participant Caller as M2M Caller
    participant Behavior as IdempotencyBehavior
    participant Store as PostgreSQL (idempotency_records)
    participant Handler as CommandHandler + IUnitOfWork

    Caller->>Behavior: POST + Idempotency-Key + Payload (SHA-256 Fingerprint)
    Behavior->>Store: 1. Tx 1: TryAcquireOrReclaimLeaseAsync (locked_until = NOW() + 60s)
    alt Lease Acquired (New Key or Expired InProgress Lease)
        Behavior->>Handler: 2. Execute Handler (Spool -> MinIO -> Enlist Document + Idempotency Completed)
        Handler->>Store: 3. Tx 2 (< 5ms Atomic Commit): Document + GenerationLog + Outbox + Idempotency(Completed)
        Handler-->>Behavior: 4. ResultDto
        Behavior-->>Caller: 201 Created / 202 Accepted
    else Existing Active Record Found
        alt Fingerprint Mismatch
            Behavior-->>Caller: 422 Unprocessable Entity (IDEMPOTENCY_KEY_REUSED)
        else Status == InProgress AND locked_until >= NOW()
            Behavior-->>Caller: 409 Conflict (IDEMPOTENCY_IN_PROGRESS + Retry-After: 2)
        else Status == Completed (Identical Retry)
            Behavior-->>Caller: Replay Stored ResultDto (Zero re-execution)
        end
    end
```

### 6.2 Selective Two-Phase Optimistic Concurrency (`ETag: "v{version}"` / `If-Match`)
- **Pragmatic Scope (Collaborative Authoring Entities Only):**
  - **Where `If-Match` IS Required:** Strictly on collaborative content/configuration update endpoints where concurrent human/automated edits risk silent lost updates: **`PUT/PATCH /api/v1/templates/{id}/**` (updating template metadata, HTML, schema, mappings, or publishing/rolling back versions)** and **`PUT /api/v1/datasets/{id}` / `PUT /api/v1/data-connections/{id}`**.
  - **Where `If-Match` is NOT Required:** Simple `DELETE` operations (revoking an `ApiKey`, removing a `User`), status toggles (`activate`/`suspend`), and job actions (`:cancel`, `:retry`), which are governed naturally by domain state-transition guards (`409 Conflict` if already terminal).
- **Two-Phase Verification Mechanics (When Required):**
  1. **Egress:** Single-resource GET and update responses emit HTTP header `ETag: "v{version}"`.
  2. **Ingress Guard:** Mutating endpoints requiring concurrency protection bind `[FromIfMatch] long expectedVersion` (`428 Precondition Required` if missing).
  3. **Phase 1 (Domain Pre-Check):** Aggregate mutation method calls `EnsureVersionMatches(expectedVersion)` (`412 Precondition Failed` on mismatch).
  4. **Phase 2 (Database Commit Check):** EF Core `.IsConcurrencyToken()` on `Version` catches mid-flight race commits (`DbUpdateConcurrencyException` $\rightarrow$ `412 Precondition Failed`).
</idempotency_and_concurrency_mechanics>

---

## 7. Pluggable Async Queue, Outbox Event Bus & Multi-Channel Notifications

<async_queue_and_outbox_mechanics>
PluggableMessagingArchitecture:
  PortAbstractionFirst: "Application and Worker layers interact with asynchronous queues and events strictly through ports in `SmkDoc.Application/Common/Interfaces/`: `IDocumentJobQueue` (for Pipeline C job claiming/leasing) and `IEventBus` (for publishing harvested Outbox domain events)."
  DefaultPostgreSqlAdapter: "In single-cluster deployments, `SmkDoc.Infrastructure/Messaging/` implements `IDocumentJobQueue` and `IEventBus` using PostgreSQL 17 `FOR UPDATE SKIP LOCKED` (`document_jobs` and `outbox_messages`) to guarantee 100% ACID atomicity with zero extra broker infrastructure."
  BrokerScaleOutReadiness: "When scaling out to high-volume multi-service topologies (> 500 jobs/sec or external microservice subscribers), `IDocumentJobQueue` and `IEventBus` can be swapped in DI to a **RabbitMQ (MassTransit) or Kafka** adapter in `SmkDoc.Infrastructure/Messaging/` with zero changes to `Domain` or `Application`."
  WorkerRolePartitioning: "`SmkDoc.Worker` binds `WorkerOptions.EnabledRoles` (`BatchJobProcessor`, `OutboxRelay`, `RetentionCleanup`) so operators can deploy dedicated microservice worker pools (e.g., 10 pods running strictly `BatchJobProcessor` and 2 pods running `OutboxRelay` + `RetentionCleanup`) from the same container image."
  MultiChannelNotifications: "Outbox event handlers (`INotificationHandler<TDomainEvent>`) drive external notifications through two standardized ports in `SmkDoc.Application/Common/Interfaces/`: **`IWebhookDispatcher`** (HMAC-SHA256 signed HTTPS callbacks for M2M job events) and **`IEmailSender`** (SMTP / AWS SES / SendGrid for user invitations, system alerts, and batch completion emails)."

LeaseAndRetryProtocol:
  ClaimCondition: "Claim next due job where `(status = 'queued' AND next_available_at <= NOW()) OR (status = 'running' AND lease_expires_at < NOW())` ordered by `created_at ASC` using `FOR UPDATE SKIP LOCKED LIMIT 1`."
  LeaseAndHeartbeat: "Workers claim queued jobs setting `status = 'running'`, `lease_owner = @workerId`, and `lease_expires_at = NOW() + @leaseDuration`. A background `PeriodicTimer` renews the lease every 20 seconds and checks `cancel_requested`. Expired leases (`lease_expires_at < NOW()`) from crashed pods are automatically reclaimed."
  RetryAndDeadLetterPolicy: "Transient failures (Gotenberg timeout, MinIO 503, DB connection drop) reschedule the job with jittered exponential backoff (`2^attempt * 2s + jitter`, up to `MaxAttempts = 3`). Deterministic failures (422 schema violation, missing template) fail the item immediately without retry."
</async_queue_and_outbox_mechanics>

---

## 8. Observability (`OpenTelemetry`) & Health Checks

<observability_and_health_checks>
ObservabilityPillars:
  1_DistributedTracing:
    SourceName: "`SmkDoc.Platform` (`ActivitySource`)"
    Propagation: "W3C TraceContext (`traceparent`). Propagate `traceId` across HTTP ingress, outbound Gotenberg/Webhook HTTP calls, RFC 9457 `ProblemDetails.traceId`, and `outbox_messages`."
  2_Metrics:
    MeterName: "`SmkDoc.Metrics` (`System.Diagnostics.Metrics.Meter`)"
    RequiredInstruments:
      - "`smk.document.render.duration` (`Histogram<double>`, unit: `ms`, tags: `format`, `pipeline`, `status`)"
      - "`smk.document.render.count` (`Counter<long>`, tags: `format`, `pipeline`, `status`)"
      - "`smk.queue.jobs.claimed` (`Counter<long>`)"
  3_HealthCheckEndpoints:
    LivenessProbe (`GET /health/live`): "Zero dependency checks; returns `200 OK` if the .NET process event loop is responsive. Used by orchestrators to decide container restarts."
    ReadinessProbe (`GET /health/ready`): "Verifies active connectivity to PostgreSQL, MinIO, Gotenberg, and Redis with a 3-second timeout. Used by load balancers to gate incoming traffic."
</observability_and_health_checks>

---

## 9. The 3 Core Document Execution Pipelines

<core_execution_pipelines>
PipelineMatrix:
| Pipeline | Entry Endpoint | Persistence & Storage (`Document` vs `GenerationLog`) | Concurrency & Idempotency | Response Contract |
|---|---|---|---|---|
| **Pipeline A: Sync Single Document** | `POST /api/v1/documents` | Spool $\rightarrow$ MinIO upload $\rightarrow$ `< 5ms` DB commit (`Document` + `DocumentVersion` stores file metadata `StorageKey`/`Sha256`; `GenerationLog` stores execution telemetry referencing `DocumentId`) | `Idempotency-Key` required; `rendering` rate-limit bulkhead | `201 Created` + `ApiResponse<GenerateDocumentDto>` carrying gateway stream URL |
| **Pipeline B: Stateless Live Preview** | `POST /api/v1/documents/preview` | **100% Ephemeral:** Zero DB writes, zero MinIO uploads, zero audit logs | No `Idempotency-Key`; allowed for `ReadOnly` keys | `200 OK` + `FileStreamResult` (`application/pdf`, `Content-Disposition: inline`) |
| **Pipeline C: Async Batch & Job Queue** | `POST /api/v1/document-jobs` | Enqueues `DocumentJob` + `DocumentJobItem` rows in `< 10ms` DB tx; processed by `DocumentJobWorker` via `IDocumentJobQueue`, uploads outputs/ZIP to MinIO, triggers Outbox Webhook/Email | `Idempotency-Key` required on `POST`; `:cancel` and `:retry` use domain state guards (no `If-Match` needed) | `202 Accepted` + `Location: /api/v1/document-jobs/{id}` + `Retry-After: 2` |
</core_execution_pipelines>

---

## 10. Architectural Decision Records (ADR) Governance & Index

<adr_governance>
WhenToWriteOrUpdateAnAdr:
  MandatoryTriggers:
    - "Introducing, replacing, or retiring an external infrastructure service, database engine, message broker, cache, or NuGet/npm core framework."
    - "Modifying multi-tenant isolation boundaries, authentication schemes, concurrency protocols, or queue/outbox mechanisms."
    - "Choosing between two architectural alternatives with significant performance, security, or operational trade-offs."
  AuthoringRule: "Store 1 decision per file in `specs/adr/{NNNN}-{kebab-case-title}.md` following the 5-section template (`Status`, `Context`, `Decision`, `Consequences`, `Enforcement`). See `00-context-governance.md` before mutating ADRs."

ActiveAdrIndex:
| ADR ID | Decision File in `specs/adr/` | Core Architectural Mandate |
|---|---|---|
| **ADR-0001** | `0001-clean-architecture-and-single-level-tenancy.md` | 5 Symmetric Modules, Single-Level `Tenant` (`Tenant-Id`), 5-Layer RLS isolation & Audited SuperAdmin Support |
| **ADR-0002** | `0002-cqrs-mediatr-and-split-persistence.md` | MediatR `ISender` + 4-stage `IPipelineBehavior` + Split Write Repository vs. ReadModel Projections |
| **ADR-0003** | `0003-postgresql-native-queue-and-transactional-outbox.md` | Pluggable `IDocumentJobQueue` & `IEventBus` ports with PostgreSQL `SKIP LOCKED` & Outbox default adapter |
| **ADR-0004** | `0004-redis-hybrid-cache-and-distributed-locks.md` | .NET 10 `HybridCache` (L1+L2 Redis 7), stampede protection, non-SoR rule, and Fail-Open fallback |
| **ADR-0005** | `0005-multi-engine-rendering-and-spool-before-commit.md` | Gotenberg/OpenXML/ClosedXML Strategy engines, 64 KB pooled `HybridSpoolStream`, Spool-Before-Commit |
| **ADR-0006** | `0006-two-phase-concurrency-and-application-idempotency.md` | Selective `ETag`/`If-Match` on Collaborative Authoring entities + Atomic `IdempotencyBehavior` |
| **ADR-0007** | `0007-exception-driven-rfc9457-and-http-resilience.md` | Typed Exceptions $\rightarrow$ RFC 9457 `ProblemDetails` (`GlobalExceptionHandler`) + Polly v8 HTTP Resilience |
</adr_governance>

---

## 11. AI System Design Guardrails (High-Frequency LLM Pitfalls to Avoid)

<ai_system_design_guardrails>
# Explicit guardrails reinforcing Sections 1–10 against distributed systems, security, and resource management flaws.

Trap1_UnboundedMemoryAllocationInRendering:
  Symptom: "Calling `MemoryStream.ToArray()`, `File.ReadAllBytesAsync()`, or buffering entire PDF/DOCX/XLSX files into `byte[]` arrays."
  WhyBad: "Allocates buffers >= 85 KB on the .NET Large Object Heap (LOH), causing severe Gen 2 GC pauses and OutOfMemory crashes under concurrent load (violates Section 1 & Section 4 `BoundedSpoolingLaw`)."
  Guardrail: "Always stream documents through `HybridSpoolStream` or `SpooledRenderOutput` using 64 KB pooled buffers (`ArrayPool<byte>.Shared`)."

Trap2_PersistenceInStatelessPreviewPipelineB:
  Symptom: "Inserting a `Document`, `GenerationLog`, or uploading temporary preview PDFs to MinIO during `POST /api/v1/documents/preview`."
  WhyBad: "Pollutes audit logs, exhausts storage IOPS on every keystroke/preview in the Studio, and violates `ReadOnly` API key guarantees (violates Section 9 `Pipeline B`)."
  Guardrail: "Keep Pipeline B 100% ephemeral: render and pipe the resulting `Stream` directly to `FileStreamResult` with zero database or MinIO writes."

Trap3_StoringSystemOfRecordStateOnlyInRedis:
  Symptom: "Storing completed `IdempotencyRecord` entries, `DocumentJob` state, or `GenerationLog` records solely in Redis without persisting to PostgreSQL."
  WhyBad: "A Redis restart or eviction causes duplicate M2M document generation and permanent loss of job/audit history (violates Section 5 `ZeroSystemOfRecordInRedis`)."
  Guardrail: "Persist durable idempotency records, job queues, outbox messages, and audit logs in PostgreSQL. Use Redis strictly for L2 `HybridCache`, rate limits, in-flight locks, and ephemeral `StagedTemplate` uploads."

Trap4_HardFailingM2MRequestsWhenRedisIsDown:
  Symptom: "Letting a `RedisConnectionException` bubble up as a `500` error when reading cached template manifests, tenant status, or dataset results."
  WhyBad: "Turns a transient cache outage into a complete M2M platform outage (violates Section 5.1 `Fail-Open` policy)."
  Guardrail: "Wrap `HybridCache` read lookups in a fail-open fallback block (Section 5.1) that logs a warning and queries PostgreSQL directly when Redis is unreachable."

Trap5_BypassingQueueAndNotificationPortsWithInMemoryChannels:
  Symptom: "Using `Channel.CreateUnbounded<T>()` or `_ = Task.Run(...)` to process async document jobs, emails, webhooks, or audit logs, or coupling Application Handlers directly to broker SDKs."
  WhyBad: "Unbounded in-memory channels lose queued work and notifications on container restart; direct broker calls create Dual-Write inconsistency (violates Section 7 `PluggableMessagingArchitecture`)."
  Guardrail: "Consume `IDocumentJobQueue`, `IEventBus`, `IEmailSender`, and `IWebhookDispatcher` ports backed by the Transactional Outbox and PostgreSQL `FOR UPDATE SKIP LOCKED` (or a configured broker adapter)."

Trap6_UnversionedEncryptionPayloads:
  Symptom: "Encrypting `DataConnection` strings without a key-version prefix (`{nonce}:{cipher}:{tag}`)."
  WhyBad: "Makes secret key rotation impossible without breaking decryption of all existing database connections (violates Section 3 `KeyVersionedEnvelopeEncryption`)."
  Guardrail: "Always format encrypted payloads as `v{keyId}:{nonceBase64}:{cipherBase64}:{tagBase64}` so historical keys can decrypt old rows while new rows use the latest key."

Trap7_HeavyDependencyChecksInLivenessProbe:
  Symptom: "Querying PostgreSQL, MinIO, or Gotenberg inside the `/health/live` endpoint."
  WhyBad: "Causes Kubernetes/Docker to enter a catastrophic restart loop across all API pods whenever a downstream database or Gotenberg container has a momentary hiccup (violates Section 8 `3_HealthCheckEndpoints`)."
  Guardrail: "Keep `/health/live` 100% dependency-free (process self-check only). Put PostgreSQL, MinIO, Gotenberg, and Redis connectivity checks strictly in `/health/ready`."

Trap8_OrphanStorageLeakOnDbCommitFailure:
  Symptom: "Uploading a rendered document or template file to MinIO and failing to clean it up if `unitOfWork.CommitAsync(ct)` subsequently throws."
  WhyBad: "Leaves unreferenced orphan files in MinIO storage buckets forever (violates Section 4 `CompensatingOrphanCleanup`)."
  Guardrail: "Wrap the post-upload `unitOfWork.CommitAsync(ct)` call in a `try/catch` that invokes compensating `storagePort.DeleteAsync(...)` (with `CancellationToken.None`) before rethrowing the exception."

Trap9_EnforcingIfMatchOnSimpleDeletesOrJobCancels:
  Symptom: "Requiring `[FromIfMatch]` on `DELETE` endpoints (revoke API key, remove user) or `:cancel` / `:retry` job actions."
  WhyBad: "Creates unnecessary caller friction forcing extra GET round-trips before simple deletes or cancellations (violates Section 6.2 `Pragmatic Scope`)."
  Guardrail: "Require `If-Match` strictly on collaborative content/config update endpoints (`Template` and `Dataset` / `DataConnection` updates). Use domain state transition guards (`409 Conflict`) for cancellations and status toggles."
</ai_system_design_guardrails>
