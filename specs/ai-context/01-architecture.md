# 01 — Clean Architecture, Solution Structure & Module Boundaries

<context_scope>
DocumentId: 01-architecture
Role: Authoritative SSoT for Clean Architecture layers, dependency rules, solution folder topology, service scaling roles, module boundaries, and architectural guardrails.
PriorityOrder:
  1_UniversalStandard: Clean Architecture inward dependency law, layer responsibilities, CQRS read/write split, and 1-UseCase-1-Responsibility service decomposition.
  2_SystemAndToolingStandard: Physical .NET 10 solution layout, 3-zone interface placement, vertical feature slice structure (MediatR), and NetArchTest enforcement.
  3_DomainModulesAndFlows: The 5 business modules, Control/Data plane zoning, cross-module communication rules, and AI architectural guardrails.
DoNotDuplicateHere:
  - Tactical design pattern implementations & DI lifetimes -> see `02-design-patterns.md`
  - System NFRs, Pipelines A/B/C, Redis caching, & queues -> see `03-system-design.md`
  - Naming conventions, suffix taxonomy, & REST route formats -> see `06-conventions.md`
  - Domain aggregate properties, invariants, & state transitions -> see `08-domain-glossary.md`
</context_scope>

---

## 1. Universal Clean Architecture & Layer Dependency Rules

<layer_dependency_rules>
CorePrinciple:
  DependencyDirection: "Strictly INWARD toward the Domain core: Api / Worker -> Infrastructure -> Application -> Domain."
  InnerLayerIsolation: "Inner layers must NEVER know about, reference, or depend on outer layers, transport protocols, or persistence frameworks."
  BoundaryContractPurity: "Transport types (HttpContext, IFormFile, IActionResult) must never enter Application. Domain Entities must never exit Application to Driving Hosts (always map to immutable *Dto records)."

```mermaid
graph TD
    Api["Driving Hosts (SmkDoc.Api / SmkDoc.Worker)"] --> App["Application Layer (SmkDoc.Application)"]
    Api -.->|"DI Composition Root Only (Program.cs / Extensions)"| Infra["Infrastructure Layer (SmkDoc.Infrastructure)"]
    Infra --> App
    App --> Domain["Domain Layer (SmkDoc.Domain)"]
    Infra --> Domain
```

LayerMatrix:
| Layer / Assembly | Permitted Project References | Allowed NuGet / Framework Dependencies | Strictly Forbidden References & Actions |
|---|---|---|---|
| **`SmkDoc.Domain`** | None (Zero project references) | .NET Base Class Library (BCL) only | **NO** EF Core, ASP.NET Core, MediatR, JSON attributes, or external SDKs. **NO** async I/O or ambient static state. |
| **`SmkDoc.Application`** | `SmkDoc.Domain` | `MediatR`, `FluentValidation`, `Microsoft.Extensions.Logging.Abstractions` | **NO** `Microsoft.EntityFrameworkCore`, `Npgsql`, `Minio`, `StackExchange.Redis`, or `Microsoft.AspNetCore.*`. |
| **`SmkDoc.Infrastructure`** | `SmkDoc.Application`, `SmkDoc.Domain` | `EF Core 10`, `Npgsql`, `Dapper`, `HybridCache`, `StackExchange.Redis`, `Minio`, `OpenXml`, `ClosedXML` | **NO** reference to `SmkDoc.Api` or `SmkDoc.Worker`. **NO** domain state transitions that belong in Domain aggregates. |
| **`SmkDoc.Api` / `SmkDoc.Worker`** | `SmkDoc.Application` (`SmkDoc.Infrastructure` referenced strictly in `Program.cs` / `Extensions/` for DI wiring) | `ASP.NET Core`, `Microsoft.Extensions.Hosting`, `Scalar.AspNetCore`, `OpenTelemetry` | **NO** direct injection of `AppDbContext` or `*Repository` in Controllers/Workers. **NO** direct mutation of `Domain` entities. |
</layer_dependency_rules>

---

## 2. Service Decomposition, CQRS Split & Transaction Boundaries

<service_decomposition_and_scaling>
ArchitecturalGoal:
  SingleResponsibilityUseCase: "1 UseCase Handler = 1 Business Action. Handlers orchestrate; they never implement low-level parsing, formatting, or byte streaming."
  HorizontalScalability: "100% of Handlers, Engines, and Adapters must be stateless across requests so API pods and Worker pods scale horizontally without sticky sessions."
  CQRSReadWriteSeparation:
    WritePath: "Command Handlers load Aggregate Roots exclusively via Domain Write Repositories (`I{Aggregate}Repository`) to enforce invariants and mutate state."
    ReadPath: "Query Handlers bypass Aggregate Roots and Write Repositories, consuming dedicated ReadModels (`I{Feature}ReadModel`) that project `.AsNoTracking()` queries directly into immutable `*Dto` records."
  SpoolBeforeCommitTransactionBoundary:
    Invariant: "Database transactions must NEVER remain open during external network or rendering I/O (Gotenberg, MinIO, external Tenant DBs)."
    ExecutionOrder: "Execute all external rendering and object storage uploads FIRST (spooling via bounded pooled streams), then open a single micro-transaction (< 5ms) via `IUnitOfWork.CommitAsync(ct)` to persist entity state and Outbox events atomically."

```mermaid
flowchart LR
    HOST["1. Driving Host\n(Controller / Worker -> ISender)"] --> UC["2. UseCase Handler\n(Orchestrator <= 5 Deps)"]
    UC --> AGG["3. Domain Aggregate\n(Pure Business Rules & State)"]
    UC --> ENG["4. Application Engine\n(Stateless Heavy Processing)"]
    UC --> PORT["5. Infrastructure Port\n(Repository / ReadModel / Storage)"]
```

ResponsibilityTiers:
  1_DrivingHost (API Controller in `SmkDoc.Api` / BackgroundService in `SmkDoc.Worker`):
    Role: "Unwrap transport inputs (e.g., `IFormFile` -> `Stream`), construct a Command or Query, and dispatch via MediatR `ISender`."
    Constraint: "Controllers inject `ISender` ONLY (1 constructor dependency). Maximum 5 LOC per controller action. Zero business branching."
  2_UseCaseOrchestrator (MediatR `IRequestHandler<TRequest, TResponse>`):
    Role: "Coordinate a single business action: normalize Value Objects -> load aggregate or call ReadModel -> invoke domain method or engine -> commit `IUnitOfWork.CommitAsync(ct)` -> return `*Dto`."
    Constraint: "1 Handler = 1 Responsibility. Maximum 5 constructor dependencies. Keep `Handle()` linear (<= 35 LOC, Cognitive Complexity <= 15, Nesting Depth <= 2) without fragmenting into single-use private methods. Never inject `ISender` to call another Handler."
  3_DomainModel (Aggregate Root / Entity / Value Object / Domain Service):
    Role: "Enforce business invariants, guard state transitions, increment concurrency `Version`, and emit Domain Events."
    Constraint: "100% pure in-memory C#. All entity state properties have `private set;` and mutate exclusively through expressive domain methods."
  4_StatelessApplicationEngine (Cohesive Processing Services):
    Role: "Encapsulate complex multi-step processing shared across Sync API and Async Worker (e.g., `IDataBindingEngine`, `IDocumentSynthesizer` in `Rendering`)."
    Constraint: "Must be 100% stateless and defined via an interface in `SmkDoc.Application/Features/{Module}/Abstractions/`."
  5_InfrastructureAdapter (Repositories, ReadModels, External Gateways):
    Role: "Execute persistence (PostgreSQL), caching (Redis `HybridCache`), object storage (MinIO), and rendering calls (Gotenberg)."
    Constraint: "Implement ports defined in `Domain` or `Application`. Never leak third-party SDK types outside `Infrastructure`."
</service_decomposition_and_scaling>

---

## 3. Solution Folder Topology & Interface Placement Rules

<solution_folder_structure>
StructuralRules:
  SymmetricModules: "All layers organize business code under the exact same 5 module names: `Tenancy`, `Identity`, `Authoring`, `Integration`, `Rendering`."
  ZeroJunkFolders: "Prohibit vague catch-all folders (`Helpers/`, `Utils/`, `Managers/`, `Services/`, `Wrappers/`). Every file belongs to a specific module feature or an explicit infrastructure concern."
  OneFeatureOneFolder: "In `SmkDoc.Application/Features/{Module}/{SliceName}/`, co-locate the Command/Query, Handler, Validator, and Dto in a single vertical-slice folder."

ThreeZoneInterfacePlacement:
  Zone1_DomainRepositories:
    Location: "SmkDoc.Domain/{Module}/I{Aggregate}Repository.cs"
    Scope: "Aggregate Root write repositories consumed exclusively by Command Handlers within the owning module."
  Zone2_ModuleApplicationPortsAndContracts:
    Location: "SmkDoc.Application/Features/{Module}/Abstractions/"
    Scope: "Module-owned read models (`I{Module}ReadModel`), module processing engines (`IDataBindingEngine`, `IDocumentSynthesizer`), and narrow read contracts exposed by this module to downstream modules (`ITenantQuotaReader`, `ITenantStatusReader` in `Features/Tenancy/Abstractions/`)."
  Zone3_CrossCuttingPlatformPorts:
    Location: "SmkDoc.Application/Common/Interfaces/"
    Scope: "Strictly technology-agnostic platform infrastructure ports shared across all modules (`ITenantContext`, `IUnitOfWork`, `IStoragePort`, `IDocumentJobQueue`, `IEventBus`, `IEmailSender`, `IWebhookDispatcher`). Zero business-specific interfaces belong in `Common/Interfaces/`."

DirectoryTree:
```text
backend-v2/
├── src/
│   ├── SmkDoc.Domain/
│   │   ├── Common/                       # BaseEntity, AggregateRoot, ValueObject, IDomainEvent, Guard, DomainException
│   │   ├── Tenancy/                      # Entities/ (Tenant), ValueObjects/ (TenantQuota), Events/, ITenantRepository.cs
│   │   ├── Identity/                     # Entities/ (User, ApiKey), ValueObjects/, Events/, IUserRepository.cs, IApiKeyRepository.cs
│   │   ├── Authoring/                    # Entities/ (Template, Font), ValueObjects/, Events/, ITemplateRepository.cs, IFontRepository.cs
│   │   ├── Integration/                  # Entities/ (DataConnection, Dataset), ValueObjects/, IDataConnectionRepository.cs, IDatasetRepository.cs
│   │   └── Rendering/                    # Entities/ (Document, DocumentJob, GenerationLog), ValueObjects/, Events/, IDocumentRepository.cs, IDocumentJobRepository.cs
│   │
│   ├── SmkDoc.Application/
│   │   ├── Common/
│   │   │   ├── Behaviors/                # LoggingBehavior, TenantGuardBehavior, ValidationBehavior, IdempotencyBehavior
│   │   │   ├── Exceptions/               # NotFoundException, PreconditionFailedException, ForbiddenException
│   │   │   ├── Interfaces/               # Platform ports ONLY (ITenantContext, IUnitOfWork, IStoragePort, IDocumentJobQueue, IEventBus, IEmailSender, IWebhookDispatcher)
│   │   │   └── Models/                   # PagedResult<T>, CursorPagedResult<T>
│   │   └── Features/
│   │       ├── Tenancy/                  # Abstractions/ (ITenantReadModel, ITenantQuotaReader, ITenantStatusReader) + Slices
│   │       ├── Identity/                 # Abstractions/ (IUserReadModel, IApiKeyReadModel) + Slices
│   │       ├── Authoring/                # Abstractions/ (ITemplateReadModel, IPublishedTemplateReader) + Slices
│   │       ├── Integration/              # Abstractions/ (IDatasetReadModel, IDatasetExecutionPort) + Slices
│   │       └── Rendering/                # Abstractions/ (IDataBindingEngine, IDocumentSynthesizer, IDocumentJobReadModel) + Slices
│   │
│   ├── SmkDoc.Infrastructure/
│   │   ├── Persistence/                  # AppDbContext, Configurations/, Repositories/, ReadModels/, Interceptors/, Outbox/, Migrations/
│   │   ├── Messaging/                    # PostgresDocumentJobQueue, OutboxEventBus (swappable to RabbitMQ/Kafka via Application ports)
│   │   ├── Notifications/                # SmtpEmailSender, HttpWebhookDispatcher
│   │   ├── Caching/                      # HybridCache decorators, RedisRateLimiter, StagedTemplateStore
│   │   ├── Storage/                      # MinioStorageAdapter, HybridSpoolStream
│   │   ├── Rendering/                    # Engines/ (Html, Docx, Xlsx), DataBinding/, Media/ (QrCode, Barcode), Schema/
│   │   ├── ExternalData/                 # SqlDrivers/ (Postgres, MySql, SqlServer), ConnectionHostValidator (SSRF guard)
│   │   └── Security/                     # JwtTokenGenerator, ApiKeyHasher, VersionedAesGcmEncryption, BcryptPasswordHasher
│   │
│   ├── SmkDoc.Api/
│   │   ├── Controllers/                  # Organized by Tenancy/, Identity/, Authoring/, Integration/, Rendering/
│   │   ├── Contracts/                    # HTTP request bodies & ApiResponse<T> / PagedApiResponse<T> envelopes
│   │   ├── Middleware/                   # TenantResolutionMiddleware, GlobalExceptionHandler
│   │   └── Extensions/                   # Composition root DI & HTTP pipeline configuration
│   │
│   └── SmkDoc.Worker/
│       ├── Workers/                      # Driving BackgroundServices (DocumentJobWorker, OutboxRelayWorker, RetentionCleanupWorker)
│       └── Program.cs                    # Worker host composition root
│
└── tests/
    ├── SmkDoc.Tests/                     # In-memory Unit Tests + Architecture Tests (NetArchTest) + Contract Parity Tests
    └── SmkDoc.IntegrationTests/          # Testcontainers PostgreSQL (RLS, Concurrency, Queue, Outbox)
```

### Golden Reference Feature Slice (Canonical Structure to Follow)
Location: `SmkDoc.Application/Features/Authoring/CreateTemplate/`
- `CreateTemplateCommand.cs` — Immutable `sealed record` implementing `IRequest<TemplateDto>`
- `CreateTemplateCommandValidator.cs` — `sealed class` inheriting `AbstractValidator<CreateTemplateCommand>`
- `CreateTemplateCommandHandler.cs` — `sealed class` implementing `IRequestHandler<CreateTemplateCommand, TemplateDto>`
- `TemplateDto.cs` — Immutable output `sealed record` returned across the Application boundary (never return a Domain Entity)
</solution_folder_structure>

---

## 4. Business Module Boundaries & Cross-Module Communication

<module_boundaries>
ArchitecturalPlanes:
  ControlPlane:
    RoutePrefix: "/api/v1/management/**"
    Authority: "SuperAdmin only (`RequireSuperAdmin`). Operates across tenants without ambient `Tenant-Id` header; target `TenantId` is explicitly specified in the management route/command."
    OwnedByModule: "Tenancy (and platform-level user administration in Identity)."
  DataPlane:
    RoutePrefix: "/api/v1/** (excluding /management, /auth, /health)"
    Authority: "M2M `Authorization: ApiKey` or Portal `Bearer JWT` + mandatory `Tenant-Id` header."
    TenantResolutionRule: "Tenancy is resolved strictly at HTTP ingress middleware from the verified credential + `Tenant-Id` header and exposed via `ITenantContext`. Data-plane request bodies, query strings, and commands must NEVER accept `TenantId` from caller payloads."
    IsolationRule: "Regular users without membership in the requested `Tenant-Id` receive `404 Not Found` (anti-enumeration). `SuperAdmin` may switch into any active `Tenant-Id` for operational support, with every mutation audited under the SuperAdmin's `CallerIdentity`."

ModuleCatalog:
| Module | Bounded Responsibility | Owned Aggregate Roots | Consumed Upstream Module Contracts (`Features/{Upstream}/Abstractions/`) |
|---|---|---|---|
| **`Tenancy`** | Tenant lifecycle, quotas, egress CIDR allow-lists | `Tenant` | None (Foundation module) |
| **`Identity`** | Users, tenant memberships, M2M API keys, JWT/Refresh tokens | `User`, `ApiKey` | `Tenancy` (`TenantId`, `ITenantStatusReader`) |
| **`Authoring`** | Templates, immutable published versions, staged uploads, fonts | `Template`, `Font` | `Tenancy` (`TenantId`) |
| **`Integration`** | External tenant DB connections (SSRF-guarded) and SQL datasets | `DataConnection`, `Dataset` | `Tenancy` (`TenantId`, `ITenantStatusReader`) |
| **`Rendering`** | Sync generation (A), live preview (B), async batch jobs (C), audit logs | `Document`, `DocumentJob`, `GenerationLog` | `Tenancy` (`TenantId`, `ITenantQuotaReader`), `Authoring` (`IPublishedTemplateReader`), `Integration` (`IDatasetExecutionPort`) |

CrossModuleCommunicationRules:
  1_NoDirectAggregateOrRepositorySharing:
    Invariant: "Module A must NEVER inject Module B's Write Repository (`I{Aggregate}Repository`), mutate Module B's entities, or define EF Core navigation properties across modules."
  2_SynchronousReadViaNarrowPort:
    Invariant: "When Module A requires read-only data from Module B during a request, consume Module B's narrow public read interface placed in `Application/Features/{ModuleB}/Abstractions/` (e.g., `Rendering` consumes `ITenantQuotaReader` from `Features/Tenancy/Abstractions/`)."
  3_AsynchronousSideEffectsViaDomainEventsAndOutbox:
    Invariant: "Cross-module side effects (e.g., evicting auth cache when an `ApiKey` is revoked or a `Tenant` is suspended) must publish a `DomainEvent` harvested into `outbox_messages` within the same transaction."
</module_boundaries>

---

## 5. Automated Architecture Test Enforcement (`NetArchTest.Rules`)

<architecture_test_enforcement>
EnforcementPolicy:
  TestProject: "backend-v2/tests/SmkDoc.Tests/Architecture/"
  ExecutionCommand: "dotnet test backend-v2/tests/SmkDoc.Tests/SmkDoc.Tests.csproj -c Release --filter FullyQualifiedName~Architecture"
  ZeroAllowListRule: "Architecture tests must enforce rules across 100% of assemblies without permanent bypass allow-lists."

MandatoryArchitectureAssertions:
```csharp
public sealed class ArchitectureDependencyTests
{
    [Fact]
    public void Domain_Should_Have_Zero_External_Dependencies()
    {
        var result = Types.InAssembly(typeof(AggregateRoot<>).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "SmkDoc.Application",
                "SmkDoc.Infrastructure",
                "SmkDoc.Api",
                "SmkDoc.Worker",
                "Microsoft.EntityFrameworkCore",
                "MediatR")
            .GetResult();

        result.IsSuccessful.Should().BeTrue();
    }

    [Fact]
    public void Application_Should_Not_Depend_On_Outer_Layers_Or_Persistence_Sdks()
    {
        var result = Types.InAssembly(typeof(IUnitOfWork).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "SmkDoc.Infrastructure",
                "SmkDoc.Api",
                "SmkDoc.Worker",
                "Microsoft.EntityFrameworkCore",
                "Npgsql",
                "Minio",
                "StackExchange.Redis",
                "Microsoft.AspNetCore")
            .GetResult();

        result.IsSuccessful.Should().BeTrue();
    }

    [Fact]
    public void Infrastructure_Should_Not_Depend_On_Driving_Hosts()
    {
        var result = Types.InAssembly(typeof(AppDbContext).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny("SmkDoc.Api", "SmkDoc.Worker")
            .GetResult();

        result.IsSuccessful.Should().BeTrue();
    }

    [Fact]
    public void Api_Outside_Composition_Root_Should_Not_Reference_Infrastructure_Or_Domain_Entities()
    {
        var result = Types.InAssembly(typeof(Program).Assembly)
            .That().DoNotResideInNamespace("SmkDoc.Api.Extensions")
            .And().DoNotHaveName("Program")
            .ShouldNot()
            .HaveDependencyOnAny("SmkDoc.Infrastructure", "SmkDoc.Domain")
            .GetResult();

        result.IsSuccessful.Should().BeTrue();
    }

    [Fact]
    public void Controllers_Should_Be_Sealed_And_Inject_Only_ISender()
    {
        var controllers = Types.InAssembly(typeof(Program).Assembly)
            .That().Inherit(typeof(ControllerBase))
            .GetTypes();

        foreach (var controller in controllers)
        {
            controller.IsSealed.Should().BeTrue($"{controller.Name} must be sealed");
            var ctorParams = controller.GetConstructors().SelectMany(c => c.GetParameters()).ToList();
            ctorParams.Should().ContainSingle(
                p => p.ParameterType == typeof(ISender),
                $"{controller.Name} must inject only MediatR ISender");
        }
    }

    [Fact]
    public void Handlers_Should_Be_Sealed_Never_Inject_ISender_And_Have_At_Most_5_Dependencies()
    {
        var handlers = Types.InAssembly(typeof(IUnitOfWork).Assembly)
            .That().ImplementInterface(typeof(IRequestHandler<,>))
            .GetTypes();

        foreach (var handler in handlers)
        {
            handler.IsSealed.Should().BeTrue($"{handler.Name} must be sealed");
            foreach (var ctor in handler.GetConstructors())
            {
                ctor.GetParameters().Length.Should().BeLessOrEqualTo(5,
                    $"{handler.Name} exceeds 5 constructor dependencies; extract a cohesive Engine or Domain method");
                ctor.GetParameters().Should().NotContain(p => p.ParameterType == typeof(ISender),
                    $"{handler.Name} must not inject ISender to call other handlers");
            }
        }
    }
}
```
</architecture_test_enforcement>

---

## 6. AI Architectural Guardrails (High-Frequency LLM Pitfalls to Avoid)

<ai_architectural_guardrails>
# Explicit guardrails reinforcing Sections 1–5 against common LLM pre-training biases.

Trap1_PassThroughServiceLayer:
  Symptom: "Creating a `TemplateService` or `DocumentManager` class between a MediatR `Handler` and a `Repository`."
  WhyBad: "Introduces useless pass-through indirection and bloats DI (violates Section 2 `ResponsibilityTiers`)."
  Guardrail: "In CQRS Clean Architecture, the MediatR `IRequestHandler` IS the application service. Only extract a separate Application Engine (in `Features/{Module}/Abstractions/`) when encapsulating complex, reusable multi-step processing shared across API handlers and background workers."
  Contrast:
    Bad:  "Controller -> Handler -> TemplateService (pass-through) -> ITemplateRepository"
    Good: "Controller -> Handler -> Domain Aggregate + ITemplateRepository"

Trap2_AnemicDomainInHandler:
  Symptom: "Mutating entity properties or checking business status rules directly inside the Application `Handler`."
  WhyBad: "Scatters domain invariants across handlers and bypasses version increments and domain events (violates Section 2 `3_DomainModel`)."
  Guardrail: "Keep all entity property setters `private set;`. Mutate state exclusively via domain methods on the Aggregate Root."
  Contrast:
    Bad:  "template.Status = TemplateStatus.Published; template.Version++;"
    Good: "template.PublishVersion(versionNumber, timeProvider.GetUtcNow());"

Trap3_UsingWriteRepositoryForReadQueries:
  Symptom: "Injecting `I{Aggregate}Repository` inside a `Get*QueryHandler` or `List*QueryHandler` and mapping entities to DTOs in memory."
  WhyBad: "Hydrates full aggregate graphs (including large JSONB/child collections) and enables unnecessary EF change tracking (violates Section 2 `CQRSReadWriteSeparation`)."
  Guardrail: "Write Repositories (`SmkDoc.Domain/{Module}/`) are strictly for Commands. Queries must consume a dedicated `I{Module}ReadModel` (`SmkDoc.Application/Features/{Module}/Abstractions/`) implemented in Infrastructure using `.AsNoTracking()` and `.Select(...)` projections directly to `*Dto` records."

Trap4_BoundaryTypeLeakage:
  Symptom: "Passing `IFormFile` or `HttpContext` into an Application Command, or returning a `Domain` entity from a Handler to a Controller."
  WhyBad: "Couples Application to ASP.NET Core HTTP transports and leaks internal domain schema to public API wire contracts (violates Section 1 `BoundaryContractPurity`)."
  Guardrail: "Unwrap `IFormFile` into `(Stream Content, string FileName, string ContentType)` in the Controller. Always map outcomes to immutable `*Dto` records before returning from a Handler."

Trap5_GlobalInterfacesFolderDumping:
  Symptom: "Placing every new repository, read model, or module contract interface into `SmkDoc.Application/Common/Interfaces/`."
  WhyBad: "Turns `Common/Interfaces/` into a 50-file god folder coupling all modules together (violates Section 3 `ThreeZoneInterfacePlacement`)."
  Guardrail: "Follow `ThreeZoneInterfacePlacement` in Section 3 strictly: Write Repositories in `Domain/{Module}/`, Module ReadModels/Engines/Public Contracts in `Application/Features/{Module}/Abstractions/`, and only technology-agnostic platform infrastructure ports (`ITenantContext`, `IUnitOfWork`, `IStoragePort`, `IDocumentJobQueue`, `IEventBus`, `IEmailSender`, `IWebhookDispatcher`) in `Application/Common/Interfaces/`."

Trap6_HorizontalTechnicalFoldersInApplication:
  Symptom: "Creating top-level `Application/Services/`, `Application/DTOs/`, or `Application/Validators/` folders."
  WhyBad: "Breaks vertical slice cohesion; forces developers and LLMs to jump across 4 directories to edit 1 feature (violates Section 3 `OneFeatureOneFolder`)."
  Guardrail: "Co-locate `Command/Query`, `Handler`, `Validator`, and `*Dto` together inside `SmkDoc.Application/Features/{Module}/{SliceName}/`."

Trap7_ExternalIoInsideDbTransaction:
  Symptom: "Opening or holding a database transaction before calling external rendering or storage services (Gotenberg, MinIO, external Tenant DBs)."
  WhyBad: "Holds database connection pool locks open for 2–5 seconds during heavy I/O, leading to rapid connection pool exhaustion under concurrent load (violates Section 2 `SpoolBeforeCommitTransactionBoundary`)."
  Guardrail: "Enforce Spool-Before-Commit. Execute Gotenberg rendering and MinIO streaming FIRST using bounded pooled streams. Call `IUnitOfWork.CommitAsync(ct)` only at the very end to persist metadata and Outbox records in a single micro-transaction (< 5ms)."

Trap8_TenantIdInRequestBody:
  Symptom: "Accepting `TenantId` as a property in a Data-Plane request body, route query string, or Data-Plane Command record."
  WhyBad: "Creates a severe IDOR / privilege escalation vulnerability where callers can tamper with tenant boundaries (violates Section 4 `TenantResolutionRule`)."
  Guardrail: "Data-plane endpoints and commands must NEVER accept `TenantId` from untrusted caller payloads. Tenancy is resolved strictly at HTTP ingress middleware from the verified credential + `Tenant-Id` header and accessed via `ITenantContext`."
</ai_architectural_guardrails>
