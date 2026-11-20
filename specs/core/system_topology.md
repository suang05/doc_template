# [CORE-001]: system_topology.md — System Topology, Tier Boundaries & Macro Architecture

<context>
Category: core
Domain: Master System Architecture, Tier Topology & Bounded Context Matrix
Role: Normative Target Blueprint (To-Be SSoT)
SoleResponsibilities:
  - Macro container topology (C4 Level 2) and physical solution layout
  - Macro Zoning (Control Plane vs Data Plane vs Public Plane) and Master Personas
  - The 3-Tier Guard Model hierarchy and Layered Tenant Isolation
  - Clean Architecture layer dependencies and physical assembly references
  - Bounded Context collaboration matrix and The 3 Execution Pipelines
Target: Full Stack (`backend-v2/` and `frontend-v2/`)
Platform baseline: .NET 10 / C# 14 (ADR-01)
Signal: [ARCH_EVOLUTION_CORE]
SatelliteGuards:
  - specs/core/enterprise_security.md
  - specs/core/api_wire_contracts.md
  - specs/core/architecture_decisions.md
</context>

---

## 1. Macro Container Topology & Access Boundaries

### 1.1 Container Topology (C4 Level 2)

```mermaid
flowchart LR
    Client["M2M Caller / Web Studio"] -->|HTTPS| Gateway["Reverse Proxy / WAF (TLS, request limits)"]
    Gateway --> Api["SmkDoc.Api (stateless, N replicas)"]
    Api -->|SQL| Pg[("PostgreSQL: business data, outbox, document_jobs, idempotency_keys")]
    Api -->|"S3 API (private network)"| Minio[("MinIO: templates, outputs, archives")]
    Api -->|cache, draft, rate limit| Redis[("Redis: caches only, no system of record")]
    Api -->|"HTTP (no egress)"| Gotenberg["Gotenberg Chromium cluster"]
    Worker["SmkDoc.Worker (BackgroundService, N replicas)"] -->|"claim jobs / outbox (SKIP LOCKED)"| Pg
    Worker --> Minio
    Worker --> Gotenberg
    Api -.->|"tenant-approved egress only"| TenantDb[("Tenant databases")]
    Worker -.->|"tenant-approved egress only"| TenantDb
```

* **Stateless API & Workers:** `SmkDoc.Api` and `SmkDoc.Worker` share Application, Domain, and Infrastructure assemblies; composition roots differ strictly by hosting model (ASP.NET Core HTTP vs BackgroundService).
* **Zero System-of-Record Cache:** Redis is strictly an ephemeral cache (draft cache, tenant status cache, rate limits). Zero business or idempotency state lives solely in Redis.
* **Single Database Queue:** PostgreSQL is the sole system of record and batch job queue (ADR-02). Zero external message brokers.
* **Network Isolation:** Gotenberg, MinIO, Redis, and PostgreSQL are never exposed to public ingress. Gotenberg has zero external network egress.

---

### 1.2 Master Caller Personas & Access Boundaries

| Caller Persona | Access Plane | Auth Scheme | Tenant Binding | Authorization Scope & Invariants |
|---|---|---|---|---|
| **M2M Automated Systems** | Data Plane | `Authorization: ApiKey smk_live_...` | Strictly 1 `ProjectId` | Scoped to project-owned templates, datasets, and generation pipelines. |
| **Web Studio Authors** | Data Plane | `Authorization: Bearer <JWT>` | Header `Project-Id` (UUID) | User interacts with active workspace; must be member of project. |
| **Platform Operators** | Control Plane | `Authorization: Bearer <JWT>` | Route / Command parameter | `RequireSuperAdmin` policy. Zero standing access to customer data. |
| **End-Users (Recipients)** | None | None | None | External customers receiving PDFs; zero accounts or presence in system. |

---

### 1.3 Architectural Planes: Macro Zoning

| Architectural Plane | Route Pattern | Authority & Context Requirements | Allowed Operations & Prohibitions |
|---|---|---|---|
| **Control Plane** | `/api/v1/management/**` | Policy: `RequireSuperAdmin`. Target `ProjectId` passed in route or command. | Project provisioning, quota allocations, global font catalog, audit views. **Zero ambient tenant context.** |
| **Data Plane** | `/api/v1/**` (excl. `/management/`, `/auth/`) | Ambient `ICurrentProjectContext` from `Project-Id` header (ADR-03). | Templates, documents, batch jobs, datasets, field mappings. **SuperAdmin blocked by default.** |
| **Public / Auth Zone** | `/api/v1/auth/**`, `/scalar/**`, `/health` | Pre-tenant. Unauthenticated or public identity exchange. | User login, token refresh, health checks, OpenAPI specifications. |

---

## 2. Physical Solution Structure & Clean Architecture Invariants

### 2.1 Spatial Solution Layout

```
backend-v2/
├── src/
│   ├── SmkDoc.Domain/                       # 100% Framework-free Domain POCOs & Value Objects
│   │   ├── Common/ValueObjects/             # Shared Kernel IDs (ProjectId, CompanyId, UserId)
│   │   └── Modules/{Context}/Entities/      # Domain Entities & Aggregates
│   ├── SmkDoc.Application/                  # CQRS Slices & UseCases (Feature-first)
│   │   ├── Common/Ports/                    # Application Ports (IUnitOfWork, ICurrentProjectContext)
│   │   └── Modules/                         # Bounded Context Slices
│   │       ├── Authoring/                   # Template design, versioning, snapshots
│   │       ├── DataBinding/                 # JSON schema mapping & validation engine
│   │       ├── IdentityAccess/              # API keys, user roles, authentication
│   │       ├── Integration/                 # External tenant database connectors
│   │       ├── Rendering/                   # Pipelines A, B, C UseCases
│   │       └── TenantManagement/            # Project provisioning, quotas, companies
│   ├── SmkDoc.Infrastructure/               # Persistence, ORM, Gotenberg, MinIO Adapters
│   │   ├── Persistence/                     # AppDbContext, Repositories, RLS, Interceptors
│   │   ├── Rendering/                       # Gotenberg client, OpenXML, ClosedXML engines
│   │   └── Storage/                         # MinIO S3 client & stream handlers
│   ├── SmkDoc.Api/                          # ASP.NET Core Presentation Layer
│   │   ├── Controllers/                     # Thin controllers (<= 5 LOC per action)
│   │   └── Middleware/                      # TenantResolutionMiddleware, ExceptionHandler
│   └── SmkDoc.Worker/                       # Background Service Host (Pipeline C Engine)
│       └── Workers/                         # DocumentJobWorker (PostgreSQL SKIP LOCKED)
└── tests/
    ├── SmkDoc.Tests/                        # Pure in-memory Unit Tests (NSubstitute, FakeTimeProvider)
    └── SmkDoc.IntegrationTests/             # Wire & DB Integration Tests (Testcontainers PostgreSQL)

frontend-v2/
└── src/
    ├── app/                                 # Next.js 15 App Router (Server & Client boundaries)
    ├── components/                          # Shared UI Design System primitives
    ├── features/                            # Domain-specific Feature modules
    ├── lib/                                 # API client, Next.js proxy route handler
    └── tokens/                              # Tailwind tokens, typography, CSS vars
```

---

### 2.2 Clean Architecture Layer Invariants Matrix

```mermaid
graph TD
    Api["Presentation (SmkDoc.Api / SmkDoc.Worker)"] --> App["Application (SmkDoc.Application)"]
    Api -.->|"composition root only"| Infra["Infrastructure (SmkDoc.Infrastructure)"]
    Infra --> App
    App --> Domain["Domain Core (SmkDoc.Domain)"]
    Infra --> Domain
```

| Layer | Permitted References | Forbidden References | Primary Stereotypes & Invariants |
|---|---|---|---|
| **`SmkDoc.Domain`** | BCL Only | EF Core, ASP.NET Core, Infrastructure, Application | Aggregate roots, Value Objects, Domain Events, Repository interfaces. 100% framework-free. |
| **`SmkDoc.Application`** | Domain | EF Core, Npgsql, ASP.NET Core, MinIO SDK | CQRS UseCases (`IUseCase<TReq, TRes>`), Commands, Queries, Application Ports (`IUnitOfWork`, `ICurrentProjectContext`), Exception definitions. |
| **`SmkDoc.Infrastructure`** | Application, Domain | Presentation (`SmkDoc.Api`) | Port implementations, EF Core DbContext, Repositories, MinIO adapter, Gotenberg HTTP client, Outbox interceptor. |
| **`SmkDoc.Api` / `Worker`** | Application, Infrastructure (Composition Root) | Domain internal mutation | Thin controllers ($\le 5$ LOC), BackgroundServices, Program.cs DI composition, Global exception filter. |

---

## 3. The 3-Tier Guard Model & Defense-in-Depth Hierarchy

### 3.1 The 3-Tier Guard Flow

```mermaid
flowchart TD
    subgraph Tier1 ["Tier 1: Perimeter Guard (Authentication, Tenant Resolution, Authorization)"]
        A[Incoming HTTP Request] --> B{Authenticated?}
        B -- No --> B_Err["Unauthorized (401)"]
        B -- Yes --> C{Route Plane?}
        C -- "Control Plane" --> C_Auth{SuperAdmin?}
        C_Auth -- No --> C_Forbid["Forbidden (403)"]
        C_Auth -- Yes --> C_Ctrl["Control Plane UseCase"]
        C -- "Data Plane" --> D{"Project-Id present & matches credential?"}
        D -- Missing --> D_Err["ProjectContextRequired (400)"]
        D -- Mismatch --> D_Mis["ProjectContextMismatch (400)"]
        D -- Resolved --> E{"Project active & caller is member?"}
        E -- "Unknown / Not Member" --> E_404["NotFound (404) [Anti-Enumeration]"]
        E -- "SuperAdmin w/o Grant" --> E_Cross["CrossTenantAccessDenied (403)"]
        E -- Deactivated --> E_Deact["ProjectDeactivated (403)"]
    end

    subgraph Tier2 ["Tier 2: Application Guard (UseCase, Trusted Zone)"]
        E -- Permitted --> F["Parse inputs, resolve tenant when consumed"]
        F --> G{"Preconditions and entity existence?"}
        G -- Missing --> G_404["NotFoundException (404)"]
        G -- Collision --> G_409["ConflictException (409)"]
        G -- "Version mismatch" --> G_412["PreconditionFailedException (412)"]
        G -- "Schema invalid" --> G_422["SchemaValidationException (422)"]
    end

    subgraph Tier3 ["Tier 3: Domain Invariants (Entities and Value Objects)"]
        G -- Valid --> H["Domain verbs / factory methods"]
        H --> I{"Valid business invariant?"}
        I -- "Invalid format / empty" --> I_400["DomainValidationException (422)"]
        I -- "Illegal state transition" --> I_BRV["BusinessRuleViolationException (409)"]
        I -- "Valid state" --> J["IUnitOfWork.CommitAsync (entities + outbox)"]
    end
```

---

### 3.2 Tier Responsibilities & Error Mapping

| Tier Level | Physical Component | Scope & Responsibilities | Resulting RFC 9457 HTTP Status |
|---|---|---|---|
| **Tier 1: Perimeter Guard** | ASP.NET Core Middleware & Authentication Handlers | Authenticate caller; resolve `Project-Id`; enforce anti-enumeration (404 for unknown tenant); verify plane access. | `400 Bad Request`<br>`401 Unauthorized`<br>`403 Forbidden`<br>`404 Not Found` |
| **Tier 2: Application Guard** | UseCase Execution Body (`PEMR Rhythm`) | Verify idempotency; ensure aggregate existence; validate Two-Phase Concurrency tokens (`If-Match`); check tenant quotas. | `404 Not Found`<br>`409 Conflict`<br>`412 Precondition Failed`<br>`422 Unprocessable Entity`<br>`428 Precondition Required` |
| **Tier 3: Domain Invariants** | Aggregate Roots & Value Objects | Enforce parameter encapsulation, slug formats, state transition guards, and business invariant integrity. | `409 Conflict`<br>`422 Unprocessable Entity` |

---

### 3.3 Layered Multi-Tenant Defense-in-Depth

```
[Layer 1: Perimeter]      => TenantResolutionMiddleware validates Project-Id header against credential claims.
[Layer 2: ORM Read]       => EF Core Global Query Filter on all IMustHaveProject entities (fail-closed: unresolved = 0 rows).
[Layer 3: ORM Write]      => TenantWriteEnforcementInterceptor enforces ProjectId assignment on newly added entities.
[Layer 4: Database RLS]   => PostgreSQL Row-Level Security (SET LOCAL app.current_project_id = @id) per transaction.
[Layer 5: Code Analyzer]  => BannedApiAnalyzers forbid .IgnoreQueryFilters() and raw SQL string interpolation.
[Layer 6: Background]     => Workers set ambient tenant explicitly via ITenantScope.Begin(job.ProjectId).
```

>> SSoT DELEGATION: Detailed multi-tenant mechanics governed strictly by [../backend/subsystems/multi_tenant_pipeline.md](../backend/subsystems/multi_tenant_pipeline.md).  
> *Boundary Contract: Inputs: `Project-Id` (UUID) + Credential Claims. Invariants: Fail-closed; missing/cross-tenant resources return 404.*

---

## 4. Bounded Context Collaboration & The 3 Execution Pipelines

### 4.1 Bounded Context Collaboration Matrix

| Bounded Context | Authoritative Aggregates | Upstream Contexts | Published Contracts & Ports |
|---|---|---|---|
| **`TenantManagement`** | `Company`, `Project`, `ProjectQuota`, `Font` | None | `ProjectId`, `CompanyId`, `IProjectStatusReader`, `IQuotaReader` |
| **`IdentityAccess`** | `User`, `ApiKey`, `UserProjectRole` | `TenantManagement` | `UserId`, `ApiKeyId`, `ICurrentProjectContext`, `IApiKeyIssuer` |
| **`Authoring`** | `Template`, `TemplateVersion`, `FieldMapping` | `TenantManagement`, `IdentityAccess` | `TemplateId`, `TemplateSlug`, `TemplateVersionId`, `TemplatePublishedDomainEvent` |
| **`Integration`** | `DataConnection`, `Dataset` | `TenantManagement` | `DataConnectionId`, `DatasetId`, `IConnectionHostValidator` |
| **`DataBinding`** | None (Stateless Engine) | `Authoring`, `Integration` | `IDataBindingEngine`, `BoundDocumentData` |
| **`Rendering`** | `Document`, `GenerationLog`, `DocumentJob` | `Authoring`, `DataBinding`, `TenantManagement` | `DocumentId`, `DocumentJobId`, `RenderEngineType`, `OutputFormat` |

---

### 4.2 The 3 Core Execution Pipelines

```
[PIPELINE_A: M2M SYNCHRONOUS DOCUMENT GENERATION]
HTTP Request (Authorization: ApiKey, Idempotency-Key)
  => Tier 1 Guards (ApiKey auth => ProjectContextMiddleware => Authorization)
  => DocumentGenerationController (<= 5 LOC)
  => GenerateDocumentUseCase (PEMR Rhythm)
       Step 1 Parse:  Value Objects, Tenant (GetRequiredProjectId), Idempotency claim
       Step 2 Ensure: Quota check (IQuotaReader), Published TemplateVersion snapshot,
                      Dataset extraction & JSON Schema validation (IDataBindingEngine)
       Step 3 Mutate:
         3a. Render via engine (Gotenberg / OpenXML / ClosedXML) using 64 KB pooled buffers.
             Compute exact SizeBytes and SHA-256 checksum in transit.
         3b. Stream upload to MinIO (outputs/{projectId}/{yyyy/MM/dd}/{documentId}.{ext}).
         3c. Persist Document + GenerationLog + IdempotencyRecord + OutboxMessage
             atomically in ONE short DB transaction (< 5 ms).
       Step 4 Return: 201 Created JSON metadata carrying Gateway streaming URL.

[PIPELINE_B: WEB STUDIO LIVE PREVIEW (NON-PERSISTENT)]
HTTP Request (JWT Bearer)
  => Tier 1 Guards (JWT auth => ProjectContextMiddleware => Authorization)
  => PreviewController (<= 5 LOC)
  => PreviewDocumentUseCase (Single SSoT for Monaco HTML / Template Draft)
  => Gotenberg sandboxed Chromium (zero egress, JS disabled, memory bounded)
  => Stream rendered bytes directly to HTTP response stream (FileStreamResult)
  => ZERO database mutation and ZERO MinIO persistence.

[PIPELINE_C: ASYNC BATCH DOCUMENT JOBS (POSTGRESQL SKIP LOCKED)]
HTTP Request (API Key or JWT, Idempotency-Key REQUIRED)
  => Tier 1 Guards => EnqueueDocumentJobUseCase
  => INSERT INTO document_jobs (status = 'Queued') in short DB transaction => HTTP 202 Accepted.
  => Background processing governed by DocumentJobWorker via FOR UPDATE SKIP LOCKED.
```

>> SSoT DELEGATION: Detailed Pipeline C mechanics, workers, and SQL queue lease queries governed strictly by [../backend/subsystems/async_jobs_and_workers.md](../backend/subsystems/async_jobs_and_workers.md).  
> *Boundary Contract: Inputs: `EnqueueDocumentJobCommand`. Storage: `document_jobs` table. Concurrency: `FOR UPDATE SKIP LOCKED`. Throws: `ConflictException` on duplicate idempotency key.*

---

## 5. Macro Architectural Firewalls

The following structural rules are non-negotiable and enforced via automated architecture tests (`SmkDoc.Tests/Architecture/` using `NetArchTest.Rules`):

```yaml
DomainIntegrityFirewall:
  Invariant: "SmkDoc.Domain is strictly framework-free. Zero EF Core, ASP.NET Core, or SDK dependencies."
  EnforcementRule: "Types().That().ResideInNamespace('SmkDoc.Domain').ShouldNot().HaveDependencyOnAny('Microsoft.EntityFrameworkCore', 'Microsoft.AspNetCore', 'Npgsql')"

PersistenceIsolationFirewall:
  Invariant: "SmkDoc.Application never references EF Core DbContext or database drivers directly. Commands consume repository interfaces; Queries consume read models."
  EnforcementRule: "Types().That().ResideInNamespace('SmkDoc.Application').ShouldNot().HaveDependencyOnAny('Microsoft.EntityFrameworkCore', 'Npgsql')"

ApiOrchestrationFirewall:
  Invariant: "API Controllers contain zero business logic. They translate HTTP requests, invoke exactly one UseCase, and return ApiResponse<T> or stream."
  EnforcementRule: "Action LOC <= 5. No branching on domain entities inside controller bodies."

TenantIsolationFirewall:
  Invariant: "All tenant-owned queries must fail-closed via Project-Id header and EF Core global filters. Zero cross-tenant data leakage."
  EnforcementRule: "BannedApiAnalyzers forbid .IgnoreQueryFilters() and raw SQL string interpolation platform-wide."
```
