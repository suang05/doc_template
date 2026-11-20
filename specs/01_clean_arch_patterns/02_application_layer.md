# [PATTERN-002]: 02_application_layer.md — Application Layer Design Patterns & PEMR Pipeline

<context>
Category: 01_clean_arch_patterns
Domain: Application Layer CQRS Architecture, UseCases & PEMR Pipeline
SoleResponsibilities:
  - Vertical CQRS slice topology under `Modules/{BoundedContext}/{Aggregate}/`
  - Action-centric `IUseCase<TRequest, TResponse>` execution and 4-step PEMR pipeline
  - Request validation (`FluentValidation`), immutable `*ResultDto` returns, and Two-Phase Explicit Concurrency (`ExpectedVersion`)
  - Tier 2 Application Guard, `projectContext.GetRequiredProjectId()` fail-fast, and Archetype A vs B tenancy execution
  - Modular Application DI feature installers (`{Module}ModuleExtensions.cs`)
Target: `SmkDoc.Application/` (`Modules/`, `Abstractions/`, `Common/`)
Signal: [ARCH_EVOLUTION_APPLICATION]
</context>

---

## 1. Level 1: Affirmative Application Invariants Matrix

### 1.1 The Unified Tenancy & Security Governance Spine in Application Layer
The Application Layer sits at the intersection of the system's 3-Tier Governance Hierarchy. To prevent cognitive fragmentation, every Application UseCase strictly adheres to this linear chain:

```mermaid
flowchart TD
    subgraph Macro ["1. Macro Architecture: Zoning Strategy"]
        direction TB
        CtrlPlane["Control Plane (/api/v1/management/**)\n• SuperAdmin Governance Only\n• Tenancy: Un-tenanted / Zero Standing Access (Break-Glass Required for Tenant Data)"]
        DataPlane["Data Plane (/api/v1/**)\n• Tenant Business Operations\n• Tenancy: 100% Ambient Tenant Mandatory via 'Project-Id' Header"]
    end

    subgraph Defense ["2. Defense Strategy: Defense-in-Depth (3-Tier Guard)"]
        direction TB
        Tier1["Tier 1: Perimeter Guard (ProjectContextMiddleware)\n• Gatekeeper: Who, Where, Which Tenant?\n• Rejects missing tenant with 400 (PROJECT_CONTEXT_REQUIRED) or mismatch with 400 (PROJECT_CONTEXT_MISMATCH)"]
        Tier2["Tier 2: Application Guard (UseCase PEMR Step 1 & 2)\n• Trusted Zone: Business Preconditions & Context Binding\n• Never checks HTTP headers or throws 401 Unauthorized"]
        Tier3["Tier 3: Domain Invariants & 5-Layer Isolation\n• Aggregate Root Invariants (POCO Create/Verbs)\n• Fail-Closed EF Global Filter + Write Interceptor + PostgreSQL RLS"]
        Tier1 --> Tier2 --> Tier3
    end

    subgraph Tactical ["3. Implementation Pattern: Application Tactical Patterns"]
        direction TB
        ArchA["Archetype A (Create{Aggregate} / Key-Consuming)\n• Injects: ICurrentProjectContext\n• Step 1: var projectId = projectContext.GetRequiredProjectId();\n• Throws: TenantContextNotResolvedException (500) if middleware was bypassed"]
        ArchB["Archetype B (ID-Based / Collection Queries / Updates)\n• Injects: ZERO Context (Zero Phantom Context Injection)\n• Relies on: 5-Layer Defense-in-Depth Isolation\n• Cross-tenant resource lookup returns 404 NotFoundException (No Existence Oracle)"]
    end

    DataPlane --> Tier1
    Tier2 --> ArchA
    Tier2 --> ArchB
```

* **Application Layer Location in Defense Hierarchy**: Application UseCases execute strictly within **Tier 2 (Application Guard)** in a **Trusted Zone**.
* **Zero Perimeter Duplication**: Application UseCases must NEVER re-parse HTTP headers, validate API keys, inspect JWT tokens, or throw `401 Unauthorized`. Tier 1 Perimeter Guard guarantees identity and route plane clearance before any UseCase is invoked.
* **Archetype Tactical Selection Matrix**:
  * **Archetype A (`Create{Aggregate}`, MinIO Storage, DraftCache, Tenant ApiKey)**: Injects `ICurrentProjectContext` and calls `var projectId = projectContext.GetRequiredProjectId();` in Step 1. Throws `TenantContextNotResolvedException` (`TENANT_CONTEXT_NOT_RESOLVED`, `500 Internal Server Error`) if invoked without a resolved tenant (which can only occur via a programming defect bypassing Tier 1).
  * **Archetype B (`GetById`, `Update`, `Delete`, `List`, `Preview`)**: Strictly **prohibited** from injecting `ICurrentProjectContext`. Operates on aggregate IDs or collection queries where tenant isolation is guaranteed by the 5-Layer Defense-in-Depth Isolation Architecture ([01_system_architecture.md](../00_architecture_core/01_system_architecture.md#113-tenant-isolation-layered-fail-closed)). Because Global Query Filters and PostgreSQL RLS filter by active `ProjectId`, any attempt to access another tenant's resource ID returns `null` from `FindByIdAsync` and throws `NotFoundException` (`404 Not Found`), eliminating cross-tenant existence enumeration oracles. (`403 CROSS_TENANT_ACCESS_DENIED` is reserved strictly for plane-level denial at Tier 1.)

### 1.2 Architectural Wiring & Layer Contracts
| Direction | Upstream Origin | Current Layer Role (Application Orchestrator) | Downstream Destination |
|---|---|---|---|
| **Inbound Request** | Presentation Controller | Validates line 1 via `ValidationDecorator` (`IValidator<T>`) | Application UseCase (`IUseCase<TRequest, TResponse>`) |
| **Precondition** | Normalized Value Objects | Verifies existence / business uniqueness via Domain/Read Port | Repository (`I{Aggregate}Repository.SlugExistsAsync`) |
| **Domain Mutation** | Validated Command | Checks `entity.Version != command.ExpectedVersion` (`412`) & invokes Verb | Domain Aggregate (`{Aggregate}.Create(...)` or `{Aggregate}.{Verb}(...)`) |
| **Persistence** | Mutated Aggregate | Commits transaction & writes `OutboxMessage` rows atomically | Unit of Work (`IUnitOfWork.CommitAsync(ct)`) |
| **Outbound Egress** | Mutated State | Maps directly to immutable Application DTO or Stream | Presentation Layer (`{Aggregate}ResultDto` / `Stream`) |
| **Side-Effects** | `outbox_messages` Table | Relayed asynchronously at-least-once by background worker | `OutboxRelayWorker` (Audit, Webhooks, Cache) |

### 1.3 Affirmative Application Orchestration Invariants
| Application Architectural Concern | Affirmative Application Invariant (Positive SSoT Law) | Boundary Vector |
|---|---|---|
| **Class Topology** | Exactly 1 public execution method per use case class: `Task<TResponse> ExecuteAsync(TRequest request, CancellationToken ct)`. `ct` is required (never `= default`). | Class Contract |
| **Interface Binding** | Every use case implements `IUseCase<TRequest, TResponse>` or `IUseCase<TRequest>`. Registered via `services.AddUseCase<TRequest, TResponse, TUseCase>()`. | DI Container |
| **CQRS Input Semantics** | State mutations MUST be named `*Command` (parameter named `command`). Read/Stream operations MUST be named `*Query` (parameter named `query`). All inputs are positional `sealed record` types. | Feature Slices |
| **Boundary DTO Firewall** | UseCases return dedicated immutable `*ResultDto` records or live `Stream`. Domain Entities, Aggregate Roots, and unhydrated primitives remain strictly sealed inside the Application boundary. | Presentation Egress |
| **Fail-Fast Line 1 Validation**| Payload schema and format invariants are verified at Line 1 via `ValidationDecorator` wrapping `IValidator<T>` (mapping failures to `422 VALIDATION_FAILED`). | Pipeline Ingress |
| **Temporal Determinism** | System time is retrieved exclusively via injected `TimeProvider.GetUtcNow()`. Zero ambient system clock queries (`DateTime.UtcNow`). | Temporal Context |
| **Transaction Boundary** | State mutations commit exclusively via `IUnitOfWork.CommitAsync(ct)` at egress (never holding DB transactions open across external I/O). Read queries use `*ReadModel` ports with `.AsNoTracking()`. | Data Persistence |
| **Bounded Pooled Streaming** | Binary render/export operations consume and return live `Stream`. Spooling utilizes `HybridSpoolStream` ($\le 64\text{ KB}$ pooled `ArrayPool<byte>`; $> 64\text{ KB}$ `DeleteOnClose` temp `FileStream`). Zero unbounded `byte[]` on the LOH. | Memory & GC |
| **Pagination Validation** | Paginated queries validate `Limit` (`1..100`, rejecting out-of-range values with `422 VALIDATION_FAILED` via FluentValidation). Hot-path list projections select scalar columns only via `I{Aggregate}ReadModel`. | Query Scaling |
| **Two-Phase Explicit Concurrency** | Versioned update/delete/transition commands carry `long ExpectedVersion` (bound from `If-Match: "v{version}"` by `IfMatchVersionBinder`). UseCases check `if (entity.Version != command.ExpectedVersion) throw PreconditionFailedException.VersionMismatch();` in Step 2 before mutation or external I/O, and EF Core `.IsConcurrencyToken()` on `version bigint` guards the atomic commit in Step 4 (`DbUpdateConcurrencyException` → `412 PRECONDITION_FAILED`). | Concurrency Control |
| **Single-Type File Topology** | Every `*Command`, `*Query`, `*Validator`, and `*UseCase` resides in its own isolated `{TypeName}.cs` file inside its vertical slice directory (`Commands/{SliceName}/` or `Queries/{SliceName}/`). | Physical Structure |
| **Modular Module Installers** | Each bounded context slice registers its use cases and services through dedicated `{Module}ModuleExtensions.cs` (`AuthoringModuleExtensions`, `RenderingModuleExtensions`, `IntegrationModuleExtensions`, `IdentityAccessModuleExtensions`, `TenantManagementModuleExtensions`). | DI Container |
| **Cohesive Collaborators** | Workflows consume cohesive domain/rendering ports (`IDataBindingEngine`, `IDocumentRenderer`) directly. Pure pass-through wrapper classes with zero independent logic are prohibited (`TRAP-WRAPPER-018`). | Pipeline Structure |
| **Ingestion Consolidation SSoT** | Template file placeholder scanning and draft parsing execute exclusively within `CreateTemplateUseCase` and `ParseTemplateDraftUseCase`. Standalone file scanning endpoints (`/scan-fields`) outside the draft/creation lifecycle are prohibited. | Ingestion Pipeline |
| **PEMR Step 1 Tenancy & VO Normalization** | In Archetype A UseCases, Step 1 resolves `var projectId = projectContext.GetRequiredProjectId();` and constructs/normalizes all Domain Value Objects (`{Aggregate}Slug.Create(command.Slug)`) **before** Step 2 queries `SlugExistsAsync(projectId, slug, ct)` (`TRAP-TENANT-024`). | PEMR Cadence |
| **Zero Phantom Context Injection** | UseCases inject `ICurrentProjectContext` strictly when `ProjectId` or caller identity is consumed in domain logic (Archetype A). Archetype B UseCases operating by aggregate ID or querying collections filtered by the 5-Layer Tenant Isolation pipeline **must NOT inject context** (`TRAP-TENANT-023`). | Dependency Purity |

---

## 2. Level 2: Core Application SSoT Catalogs & Cognitive Governance Engine

### 2.1 Engineering Rationale & Architectural Decisions
* **Why Action-Centric `IUseCase` over MediatR:** Eliminates runtime reflection allocations, avoids opaque pipeline behaviors, produces transparent call stacks, and guarantees compile-time verified DI.
* **Why Positional `sealed record` for Commands/DTOs:** Guarantees absolute immutability across layer boundaries, eliminates mutation side-effects, and provides zero-boilerplate structural equality.
* **Why Automatic Line-1 Validation via Decorator:** Prevents invalid or malformed payloads from touching repositories or executing expensive database queries, throwing strongly-typed `ValidationException` (`422 VALIDATION_FAILED`) immediately.
* **Why Application DTOs as Boundary Firewalls:** Domain entities must never cross the layer boundary into Presentation; prevents leaking internal domain state or triggering EF Core lazy-loading traps.
* **Why Direct Stream Return for Render/Preview:** Avoids Large Object Heap (LOH $\ge 85\text{ KB}$) RAM allocations during high-throughput document streaming.
* **Why Transactional Outbox over Post-Commit In-Memory Dispatch:** Writing `OutboxMessage` records in the same PostgreSQL transaction as `unitOfWork.CommitAsync(ct)` guarantees zero lost domain events if a pod crashes immediately after commit (`TRAP-EVENT-010`).
* **Why Two-Phase Explicit Concurrency (`ExpectedVersion`) over Ambient `IConcurrencyContext`:** Passing `long ExpectedVersion` on the Command (bound from `If-Match: "v{version}"` at the HTTP boundary) makes concurrency explicit, deterministic, and 100% unit-testable without ambient state or leaking EF Core `SetExpectedVersion` into Domain repository interfaces. Both Step 2 mismatches and Step 4 mid-flight `DbUpdateConcurrencyException` races map to the single HTTP `412 PRECONDITION_FAILED` contract.

### 2.2 Primary SSoT Interfaces & Exception Catalogue Delegation
```csharp
public interface IUseCase<in TRequest, TResponse>
{
    Task<TResponse> ExecuteAsync(TRequest request, CancellationToken ct);
}

public interface IUseCase<in TRequest>
{
    Task ExecuteAsync(TRequest request, CancellationToken ct);
}

public interface IUnitOfWork
{
    Task<int> CommitAsync(CancellationToken ct);
}

public interface ICurrentProjectContext
{
    ProjectId GetRequiredProjectId();
    ProjectId? TryGetProjectId();
    bool IsResolved { get; }
    bool IsControlPlane { get; }
    string? CallerIdentity { get; }
    UserId? UserId { get; }
    SystemRole? SystemRole { get; }
    ApiKeyId? ApiKeyId { get; }
}

public interface IHasVersion
{
    long Version { get; }
}
```

> **SSoT Delegation — Exception Catalogue & HTTP Mapping:** Application and Domain exceptions carry a stable `ErrorCode` and category, never raw HTTP status codes. The single authoritative Exception-to-HTTP mapping table lives in [06_api_contract_standards.md §3.3](../00_architecture_core/06_api_contract_standards.md#33-rfc-9457-problemdetails--the-exception-catalogue-ssot) (e.g., `ValidationException` / `DomainValidationException` → `422 VALIDATION_FAILED`, `NotFoundException` → `404`, `ConflictException` / `BusinessRuleViolationException` → `409`, `PreconditionFailedException` / `DbUpdateConcurrencyException` → `412 PRECONDITION_FAILED`, `PreconditionRequiredException` → `428 PRECONDITION_REQUIRED`, `TenantContextNotResolvedException` → `500 TENANT_CONTEXT_NOT_RESOLVED`, `CrossTenantAccessDeniedException` → `403 CROSS_TENANT_ACCESS_DENIED`).

### 2.3 Proactive Application Firewalls
```yaml
ApplicationBoundaryFirewall:
  Invariant: "UseCases must return dedicated immutable *ResultDto records or Stream."
  ActionOnViolation: "Replace Domain Entity return types with fully-hydrated *ResultDto."

MediatRProhibitionFirewall:
  Invariant: "Application layer executes use cases directly via IUseCase<TReq, TRes>."
  ActionOnViolation: "Remove MediatR IRequestHandler and register use case with AddUseCase DI."

TransactionCommitFirewall:
  Invariant: "Mutating use cases must commit state changes via IUnitOfWork.CommitAsync(ct)."
  ActionOnViolation: "Insert await unitOfWork.CommitAsync(ct) before returning ResultDto."

ZeroLOHStreamingFirewall:
  Invariant: "Binary export and render pipelines must never buffer whole payloads in byte[]."
  ActionOnViolation: "Refactor return type to live Stream with HybridSpoolStream buffering."

FileTopologyFirewall:
  Invariant: "Every *Command, *Query, *Validator, and *UseCase must live in its own {TypeName}.cs file."
  ActionOnViolation: "Split bundled types into dedicated files co-located in slice folders."

ApplicationModularDiFirewall:
  Invariant: "Application use cases and services must register strictly within their Bounded Context module extension methods, never in a monolithic root file."
  ActionOnViolation: "Extract slice registrations into Modules/{BoundedContext}/{BoundedContext}ModuleExtensions.cs."

GodServiceEliminationFirewall:
  Invariant: "Multi-action application services are 100% prohibited. Every business capability must be an isolated Action-Centric Vertical Slice implementing IUseCase<TReq, TRes>."
  ActionOnViolation: "Decompose multi-method service into discrete single-purpose UseCases."

IngestionConsolidationFirewall:
  Invariant: "File scanning and placeholder extraction must be co-located within CreateTemplate and ParseTemplateDraft UseCases."
  ActionOnViolation: "Purge standalone scanner use cases and endpoints (/scan-fields); route all ingestion through draft/creation pipelines."

UseCaseTenancyPerimeterFirewall:
  Invariant: "Tenant boundary resolution for domain mutation belongs strictly in Step 1 (Parse & Guard) of UseCase execution via projectContext.GetRequiredProjectId() strictly when ProjectId or CallerIdentity is consumed."
  ActionOnViolation: "Remove ICurrentProjectContext from controllers; invoke var projectId = projectContext.GetRequiredProjectId(); in Step 1 only in Archetype A UseCases."

ZeroPhantomContextFirewall:
  Invariant: "Inject ICurrentProjectContext only in UseCases that actively consume ProjectId or CallerIdentity in domain logic (Archetype A). UseCases operating strictly by ID or using EF Core Global Query Filters (Archetype B) must NOT inject context."
  ActionOnViolation: "Remove ICurrentProjectContext from all Archetype B UseCases (GetById, Update, Delete, List)."
```

---

## 3. Level 3: Canonical Working Archetypes (Surgical AST Recipes)

### 3.1 The Universal 4-Step PEMR Pipeline AST Blueprint
Every Application UseCase implements `IUseCase<TRequest, TResponse>` or `IUseCase<TRequest>` and executes strictly through the linear 4-step PEMR cadence:

```
Step 1: Parse & Guard        ──> Input validation, Value Object normalization, Tenancy resolution (Archetype A)
Step 2: Preconditions        ──> Business uniqueness, existence check (404), Two-Phase Concurrency pre-check (412)
Step 3: Mutate State         ──> Domain aggregate factory or mutation verb (advances Version & harvests Outbox events)
Step 4: Commit & Egress      ──> Single atomic commit (IUnitOfWork.CommitAsync) & immutable *ResultDto / Stream return
```

### 3.2 Archetype A vs Archetype B Tactical Selection Matrix
| Dimension | Archetype A: Entity-Creating / Key-Consuming | Archetype B: ID-Based / Queries / Mutating |
|---|---|---|
| **Typical Slices** | `CreateTemplate`, `CreateDataConnection`, `CreateApiKey`, `UploadFont` | `GetById`, `UpdateDetails`, `Delete`, `ListPaged`, `PreviewDocument` |
| **Context Dependency** | **MANDATORY INJECTION**: `ICurrentProjectContext` | **STRICTLY PROHIBITED**: Zero phantom context injection |
| **Step 1 Tenancy Cadence** | `var projectId = projectContext.GetRequiredProjectId();` (Fail-fast 500) | Ambient tenant guaranteed by Tier 1 Perimeter & Tier 3 SQL Filter |
| **VO Normalization** | Normalize Value Objects **before** Step 2 uniqueness checks | Normalize Value Objects **before** Step 2 existence/version checks |
| **Downstream Isolation** | Passes `projectId` directly to aggregate factory/storage bucket | Relies on EF Global Query Filter + RLS (Cross-tenant ID returns `404`) |
| **Canonical SUT** | `SmkDoc.Application.Modules.Authoring.Templates.Commands.CreateTemplate.CreateTemplateUseCase` | `SmkDoc.Application.Modules.Authoring.Templates.Commands.UpdateTemplate.UpdateTemplateUseCase` |

### 3.3 Archetype A AST Skeleton (`Create{Aggregate}UseCase`)
>> MANDATORY CANONICAL BLUEPRINT [RULE-APP-CMD-001]:
* Co-located inside `Modules/{BoundedContext}/{Aggregate}/Commands/Create{Aggregate}/`.
* Resolves `projectContext.GetRequiredProjectId()` and normalizes Value Objects at Step 1 line 1.

```csharp
public sealed class Create{Aggregate}UseCase(
    I{Aggregate}Repository {aggregate}Repository,
    ICurrentProjectContext projectContext,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IUseCase<Create{Aggregate}Command, {Aggregate}ResultDto>
{
    public async Task<{Aggregate}ResultDto> ExecuteAsync(Create{Aggregate}Command command, CancellationToken ct)
    {
        // STEP 1: Parse & Guard (Resolve required ProjectId and normalize Value Objects FIRST)
        var projectId = projectContext.GetRequiredProjectId(); // <Why: Fail-fast 500 if ambient tenant missing in Archetype A>
        var slug = {Aggregate}Slug.Create(command.Slug); // Value Object normalizes & validates invariants
        var name = {Aggregate}Name.Create(command.Name);

        // STEP 2: Ensure Preconditions (Uniqueness check using normalized VO)
        if (await {aggregate}Repository.SlugExistsAsync(projectId, slug, ct))
            throw ConflictException.DuplicateSlug((string)slug); // <Why: Guard against duplicate slug collision in tenant partition>

        // STEP 3: Mutate Domain State (Factory creates aggregate, attaches to ChangeTracker)
        var now = timeProvider.GetUtcNow(); // Invariant: Injected time for deterministic audit
        var aggregate = {Aggregate}.Create(projectId, name, slug, now);
        {aggregate}Repository.Add(aggregate);

        // STEP 4: Commit & Egress (Atomic commit + Outbox events in single fast DB transaction)
        await unitOfWork.CommitAsync(ct); // <Why: Dispatches harvested outbox events in same DB transaction>
        return aggregate.ToResultDto();
    }
}
```

### 3.4 Archetype B AST Skeleton: Two-Phase Concurrency Mutation (`Update{Aggregate}UseCase`)
>> MANDATORY CANONICAL BLUEPRINT [RULE-APP-CMD-005]:
* **Zero Phantom Context**: Omit `ICurrentProjectContext` from constructor.
* **Phase 1 (Step 2 Pre-Check)**: Verify `entity.Version == command.ExpectedVersion` (bound from `If-Match: "v{version}"`). Throw `PreconditionFailedException` (`412`) before mutation or external I/O.
* **Phase 2 (Step 4 Atomic Commit Guard)**: `SetUpdated(now)` advances `Version`. EF Core `.IsConcurrencyToken()` on `version bigint` emits `WHERE version = @expectedVersion` (`DbUpdateConcurrencyException` → `412`).

```csharp
public sealed class Update{Aggregate}UseCase(
    I{Aggregate}Repository {aggregate}Repository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IUseCase<Update{Aggregate}Command, {Aggregate}ResultDto>
{
    public async Task<{Aggregate}ResultDto> ExecuteAsync(Update{Aggregate}Command command, CancellationToken ct)
    {
        // Step 1: Parse & Guard (Normalize Value Objects; ambient tenant secured by Tier 1)
        var name = {Aggregate}Name.Create(command.Name);

        // Step 2: Ensure Preconditions (Phase 1: fail-fast on stale If-Match before mutation)
        var entity = await {aggregate}Repository.FindByIdAsync(command.Id, ct)
            ?? throw NotFoundException.For<{Aggregate}>(command.Id.Value);

        if (entity.Version != command.ExpectedVersion)
            throw PreconditionFailedException.VersionMismatch();

        // Step 3: Mutate Domain State (Advances UpdatedAt & increments Version monotonically)
        var now = timeProvider.GetUtcNow();
        entity.UpdateDetails(name, now);

        // Step 4: Commit & Egress (Phase 2: atomic persistence guarded by EF Core IsConcurrencyToken)
        await unitOfWork.CommitAsync(ct);
        return entity.ToResultDto();
    }
}
```

### 3.5 Archetype B AST Skeleton: Streaming Query (`PreviewDocumentUseCase`)
>> MANDATORY CANONICAL BLUEPRINT [RULE-APP-STRM-002]:
* Returns live `Stream` directly without intermediary `byte[]` or `MemoryStream.ToArray()` buffering.
* Uses `HybridSpoolStream` for seekable buffers; zero phantom context injection.

```csharp
public sealed class PreviewDocumentUseCase(
    ITemplateRepository templateRepository,
    IStoragePort storagePort,
    IRenderEngineFactory engineFactory) : IUseCase<PreviewDocumentQuery, Stream>
{
    public async Task<Stream> ExecuteAsync(PreviewDocumentQuery query, CancellationToken ct)
    {
        // Step 1 & 2: Parse & Ensure Preconditions (404 on missing/other-tenant template via 5-layer isolation)
        var template = await templateRepository.FindByIdAsync(query.TemplateId, ct)
            ?? throw NotFoundException.For<Template>(query.TemplateId.Value);

        // Step 3 & 4: Stream Ingress & Polymorphic Render (Bounded pooled stream egress)
        await using var artifactStream = await storagePort.OpenReadStreamAsync(StorageBuckets.Templates, template.PublishedVersion.StorageKey, ct);
        var engine = engineFactory.GetEngine(template.PublishedVersion.RenderEngineType);
        return await engine.RenderStreamAsync(artifactStream, query.PayloadJson, OutputFormat.Pdf, ct);
    }
}
```

### 3.6 Archetype B AST Skeleton: Materialized Paged Query (`List{Aggregate}sUseCase`)
>> MANDATORY CANONICAL BLUEPRINT [RULE-APP-QRY-003]:
* Validates `Page >= 1` and `Limit` (`1..100`).
* Projects directly to lightweight scalar DTOs via `I{Aggregate}ReadModel` (`.AsNoTracking()`), bypassing heavy `jsonb` payloads.

```csharp
public sealed class List{Aggregate}sUseCase(
    I{Aggregate}ReadModel readModel) : IUseCase<List{Aggregate}sQuery, {Aggregate}PagedResultDto>
{
    public async Task<{Aggregate}PagedResultDto> ExecuteAsync(List{Aggregate}sQuery query, CancellationToken ct)
    {
        var (items, totalCount) = await readModel.ListPagedAsync(query.SearchTerm, query.Page, query.Limit, query.IncludeTotal, ct);
        return new {Aggregate}PagedResultDto(items, totalCount, query.Page, query.Limit);
    }
}
```

### 3.7 Modular Application DI Composition Archetype
>> MANDATORY CANONICAL BLUEPRINT [RULE-APP-DI-006]:
* Root `AddApplicationServices()` delegates to modular Bounded Context extensions under `Modules/{BoundedContext}/{BoundedContext}ModuleExtensions.cs`.
* Prohibits monolithic dumping of all use cases or services directly into root `DependencyInjection.cs`.

```csharp
// --- File: DependencyInjection.cs (Root Application Orchestrator) ---
public static class DependencyInjection
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        // 1. Shared Engine Services & Helpers <Why: cross-cutting calculation & binding SSoT>
        services.AddScoped<IDataBindingEngine, DataBindingEngine>();

        // 2. Modular Bounded Context Installers <Why: isolates slice registrations by domain boundary>
        services.AddRenderingModule();
        services.AddAuthoringModule();
        services.AddIntegrationModule();
        services.AddIdentityAccessModule();
        services.AddTenantManagementModule();

        // 3. Automated FluentValidation Assembly Scanning <Why: fail-fast request validation>
        services.AddValidatorsFromAssemblyContaining<{AnyCommandValidator}>();

        return services;
    }
}

// --- File: Modules/{BoundedContext}/{BoundedContext}ModuleExtensions.cs ---
public static class {BoundedContext}ModuleExtensions
{
    public static IServiceCollection Add{BoundedContext}Module(this IServiceCollection services)
    {
        // Action-Centric Vertical Slices (Strictly 1 UseCase per Command/Query)
        services.AddUseCase<{Verb}{Aggregate}Command, {Aggregate}ResultDto, {Verb}{Aggregate}UseCase>();
        services.AddUseCase<Get{Aggregate}Query, {Aggregate}ResultDto, Get{Aggregate}UseCase>();

        return services;
    }
}
```

---

## 4. Level 4: Anti-Patterns & Unified Micro-Diffs

### [TRAP-APP-001]: Entity Leakage vs Application DTO
```diff
- public async Task<{Aggregate}> ExecuteAsync(Get{Aggregate}Query query, CancellationToken ct)
+ public async Task<{Aggregate}ResultDto> ExecuteAsync(Get{Aggregate}Query query, CancellationToken ct)
```
*Rationale: Domain entities leak navigation proxies, internal business states, and EF Core change tracking state.*

### [TRAP-APP-002]: MediatR Reflection Indirection vs Direct IUseCase
```diff
- public sealed class {Verb}{Aggregate}Handler : IRequestHandler<{Verb}{Aggregate}Request, {Aggregate}Result> { }
+ public sealed class {Verb}{Aggregate}UseCase : IUseCase<{Verb}{Aggregate}Command, {Aggregate}ResultDto> { }
```
*Rationale: MediatR runtime reflection allocations and hidden handler indirection obscure call stacks and degrade cold-start execution.*

### [TRAP-APP-003]: Transaction Boundary: Uncommitted Mutations
```diff
- await {aggregate}Repository.AddAsync(aggregate, ct); return aggregate.ToResultDto();
+ {aggregate}Repository.Add(aggregate); await unitOfWork.CommitAsync(ct); return aggregate.ToResultDto();
```
*Rationale: Adding an entity to repository without calling `unitOfWork.CommitAsync(ct)` results in silent loss of state changes.*

### [TRAP-APP-004]: LOH In-Memory Buffering vs Streaming Pass-Through
```diff
- using var ms = new MemoryStream(); await sourceStream.CopyToAsync(ms, ct); return ms.ToArray();
+ return await renderEngine.RenderStreamAsync(sourceStream, payload, format, ct);
```
*Rationale: Buffering binary payloads >= 85KB into byte arrays causes GC Gen 2 LOH fragmentation and OutOfMemory crashes under concurrency.*

### [TRAP-APP-005]: Direct Clock Query vs TimeProvider
```diff
- var now = DateTime.UtcNow;
+ var now = timeProvider.GetUtcNow();
```
*Rationale: Ambient system clock queries prevent deterministic test harness assertion via `FakeTimeProvider`.*

### [TRAP-APP-006]: Unbounded Query Size (Denial of Service)
```diff
- // Accepting unbounded Limit without validation (Attacker requests limit = 1_000_000)
+ RuleFor(x => x.Limit).InclusiveBetween(1, 100); // Rejects out-of-range Limit with 422 VALIDATION_FAILED
```
*Rationale: Unbounded page sizes allow malicious or misconfigured callers to exhaust database memory and connection pools.*

### [TRAP-APP-007]: Bundled Command/Validator in `*UseCase.cs` or Detached `Validators/` Bucket
```diff
- // {Verb}{Aggregate}UseCase.cs (declaring Command + Validator + UseCase together)
- // OR Validators/{Aggregate}Validators.cs (detached from slice namespace)
+ // Commands/{Verb}{Aggregate}/{Verb}{Aggregate}Command.cs
+ // Commands/{Verb}{Aggregate}/{Verb}{Aggregate}CommandValidator.cs
+ // Commands/{Verb}{Aggregate}/{Verb}{Aggregate}UseCase.cs
```
*Rationale: Every `*Command`, `*Query`, `*Validator`, and `*UseCase` MUST live in its own `{TypeName}.cs` file co-located inside its vertical slice namespace.*

### [TRAP-APP-008]: Raw HTTP `If-Match` String Parsing or Ambient `IConcurrencyContext` vs. `long ExpectedVersion`
```diff
- public sealed record Update{Aggregate}Command(Guid Id, string Name, string? IfMatch = null);
- // OR injecting ambient IConcurrencyContext / calling repository.SetExpectedVersion(entity, version)
+ public sealed record Update{Aggregate}Command({Aggregate}Id Id, string Name, long ExpectedVersion);
+ // Bound by IfMatchVersionBinder at HTTP boundary; verified via 'if (entity.Version != command.ExpectedVersion) throw PreconditionFailedException.VersionMismatch();'
```
*Rationale: Threading raw HTTP `If-Match` strings or ambient `IConcurrencyContext` obscures concurrency preconditions, while `repository.SetExpectedVersion` leaks EF Core mechanics into Domain ports.*

### [TRAP-APP-009]: Application Monolithic Composition Root & God Registration Sprawl
```diff
- // Root DependencyInjection.cs dumping 50+ UseCases across unrelated Bounded Contexts
- services.AddUseCase<GenerateDocumentCommand, ...>();
- services.AddUseCase<PreviewDocumentQuery, ...>();
- services.AddUseCase<CreateTemplateCommand, ...>();
- services.AddUseCase<LoginUserCommand, ...>();
+ // Modular Bounded Context Installers complying with system-wide CompositionRootFirewall
+ services.AddRenderingModule();
+ services.AddAuthoringModule();
+ services.AddIntegrationModule();
+ services.AddIdentityAccessModule();
+ services.AddTenantManagementModule();
```
*Rationale: Violates system-wide CompositionRootFirewall. Dumping UseCases across multiple Bounded Contexts into a single root file breaks domain isolation, masks dependencies, and generates severe merge conflicts.*

### [TRAP-APP-010]: Delayed Concurrency Validation (Missing Step 2 `entity.Version != command.ExpectedVersion`)
```diff
  // Step 2: Ensure Preconditions
  var entity = await {aggregate}Repository.FindByIdAsync(command.Id, ct) ?? throw NotFoundException.For<{Aggregate}>(command.Id.Value);
+ if (entity.Version != command.ExpectedVersion) throw PreconditionFailedException.VersionMismatch(); // Fail-fast 412 before mutation or external I/O
  // Step 3: Mutate Domain State
  entity.UpdateDetails(name, category, now);
- // Concurrency check only happens later in Step 4 CommitAsync after wasting mutation and I/O cycles!
```
*Rationale: Deferring ETag validation to CommitAsync wastes CPU cycles on domain mutations and risks executing irreversible external I/O (S3 uploads, Gotenberg rendering) for requests doomed to fail HTTP 412.*

>> SSoT DELEGATION: Document rendering pipeline composition, data binding integration, and anemic pass-through wrapper prohibitions are governed strictly by [document_rendering_mechanics.md](../03_specialized_mechanics/document_rendering_mechanics.md#trap-mech-008-pass-through-indirection-wrapper-or-intermediate-pipeline-in-rendering).
