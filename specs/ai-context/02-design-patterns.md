# 02 — C# Design Patterns, Layer Pattern Catalog & DI Lifecycle Standards

<context_scope>
DocumentId: 02-design-patterns
Role: Authoritative SSoT for universal C# design patterns, layer-by-layer Surgical AST Skeletons, required class/field/method contracts, DI lifetime and disposal lifecycle management, prohibited over-engineering patterns, and AI pattern guardrails.
PriorityOrder:
  1_UniversalStandard: Modern C# 14 GoF/Enterprise pattern taxonomy, Problem-to-Pattern decision matrix, and .NET DI lifetime/disposal rules.
  2_SystemAndToolingStandard: Layer-by-layer pattern specifications (Domain, Application, Infrastructure, Presentation/Host) with mandatory fields/methods and Surgical AST Skeletons (using Dual-Comment Strategy: leading `// STEP N:` + trailing `// <Why: ...>`).
  3_DomainWorkflowApplication: Multi-engine Strategy/Factory, Outbound SSRF-guarded Streaming Adapter, Transactional Outbox Interceptor, Scoped Worker Loop, prohibited patterns, and AI pattern guardrails.
DoNotDuplicateHere:
  - Layer dependencies, folder trees, & 3-zone interface locations -> see `01-architecture.md`
  - Redis caching keys/TTLs, queue locking SQL, & pipeline NFRs -> see `03-system-design.md`
  - Exception-to-HTTP mapping table & Polly resilience policies -> see `04-error-handling.md`
  - C# syntax rules, EF Core query mechanics, & LOC ceilings -> see `05-coding-standard.md`
</context_scope>

---

## 1. Universal C# Design Patterns & Decision Matrix

<universal_csharp_patterns>
### 1.1 Modern C# 14 Pattern Taxonomy (GoF & Enterprise Patterns)
| Pattern Category | Pattern Name | Modern C# 14 Implementation Standard | Target Layer |
|---|---|---|---|
| **Creational** | **Static Factory Method** | `public static T Create(...)` with `private` constructor to enforce invariants before object creation. | `Domain` Entities & Value Objects |
| **Creational** | **Factory + Lookup Table** | `FrozenDictionary<TKey, TStrategy>` populated from `IEnumerable<TStrategy>` for $O(1)$ thread-safe resolution. | `Infrastructure` Engine/Driver Factories |
| **Creational** | **Builder Pattern** | Fluent `*Builder` classes used **strictly in Test projects** (`SmkDoc.Tests`) to construct test fixtures. **Never** in production code (use C# `record` or Static Factory). | `Tests` only (`09-testing-quality.md`) |
| **Structural** | **Adapter (Ports & Adapters)** | `sealed` class in `Infrastructure` wrapping an external SDK (MinIO, Gotenberg, Redis) behind an `Application` interface. | `Infrastructure` Adapters |
| **Structural** | **Decorator / Pipeline** | `IPipelineBehavior<TRequest, TResponse>` wrapping cross-cutting logic around MediatR handlers (Open-Closed Principle). | `Application/Common/Behaviors/` |
| **Structural** | **Facade / Cohesive Engine** | Stateless application engine (`IDataBindingEngine`, `IDocumentSynthesizer`) coordinating multi-step subsystem work so Handlers stay $\le 5$ dependencies. | `Application/Features/{Module}/Abstractions/` |
| **Behavioral** | **Mediator & CQRS** | `ISender` dispatching immutable `IRequest<TDto>` commands/queries to single-responsibility `IRequestHandler<,>`. | `Api` / `Worker` $\rightarrow$ `Application` |
| **Behavioral** | **Strategy** | Pluggable algorithm interface (`IRenderEngine`, `ISqlDriverStrategy`) swapped by format or provider without `switch` branching in callers. | `Application` Port $\rightarrow$ `Infrastructure` |
| **Behavioral** | **Unit of Work & Outbox** | `IUnitOfWork.CommitAsync(ct)` persisting EF Core tracked changes and harvesting `IDomainEvent` into `outbox_messages` atomically. | `Application` $\rightarrow$ `Infrastructure/Persistence/` |
| **Behavioral** | **Guard Clause** | Fail-fast precondition checks (`Guard.NotNullOrWhiteSpace`, `EnsureVersionMatches`) at the top of methods to keep nesting depth $\le 2$. | All Layers |

### 1.2 Problem-to-Pattern Fast Decision Matrix
| Engineering Problem / Requirement | Canonical Pattern to Choose | Pattern ID & Target Location |
|---|---|---|
| Base entity identity, optimistic concurrency token, and domain event list | **Entity & Aggregate Root Base Kernel** | **Pattern D1** (`SmkDoc.Domain/Common/`) |
| Validating & normalizing primitive values (Slug, Email, Hash, IDs) | **Strongly-Typed ID & Self-Validating Value Object** | **Pattern D2** (`SmkDoc.Domain/{Module}/ValueObjects/`) |
| Enforcing business state rules, concurrency pre-check, and domain events | **Rich Domain Aggregate + Static Factory Method** | **Pattern D3** (`SmkDoc.Domain/{Module}/Entities/`) |
| Executing a state-mutating business use case (Create / Update / Delete) | **CQRS Command + 4-Step MediatR Handler** | **Pattern A1** (`SmkDoc.Application/Features/{Module}/{Slice}/`) |
| Fetching data for API views, paginated tables, or reports | **CQRS Query + ReadModel Projection** | **Pattern A2 & I1** (`SmkDoc.Application/Features/{Module}/`) |
| Cross-cutting logging, tenant check, validation, idempotency | **Ordered MediatR Pipeline Behavior Chain** | **Pattern A3** (`SmkDoc.Application/Common/Behaviors/`) |
| Coordinating multi-step rendering/binding shared by API and Worker | **Cohesive Stateless Application Engine** | **Pattern A4** (`SmkDoc.Application/Features/{Module}/Abstractions/`) |
| Persisting an Aggregate Root and translating DB constraint errors | **Aggregate Write Repository + Unit of Work** | **Pattern I1** (`SmkDoc.Infrastructure/Persistence/`) |
| Branching logic by file format (`HTML`/`DOCX`/`XLSX`) or DB engine | **Strategy + `FrozenDictionary` Factory** | **Pattern I2** (`SmkDoc.Infrastructure/Rendering/` or `ExternalData/`) |
| Calling external HTTP/TCP endpoints with SSRF guard & pooled streams | **Resilient Outbound Streaming Adapter** | **Pattern I3** (`SmkDoc.Infrastructure/Rendering/` or `Storage/`) |
| Reading & validating external configuration on startup | **Options Pattern with Startup Validation** | **Pattern I4** (`SmkDoc.Infrastructure/{Subsystem}/*Options.cs`) |
| Triggering reliable post-commit side effects (cache eviction, webhooks) | **Transactional Outbox Interceptor & Idempotent Consumer** | **Pattern I5** (`SmkDoc.Infrastructure/Persistence/Outbox/`) |
| Exposing HTTP endpoints or running background queue workers | **Thin Controller Dispatcher & Scoped Background Worker** | **Pattern P1 & P2** (`SmkDoc.Api/` & `SmkDoc.Worker/`) |
</universal_csharp_patterns>

---

## 2. Layer-by-Layer Tactical Pattern Catalog (Surgical AST Skeletons)

<layer_tactical_patterns>

### 2.1 Domain Layer Patterns (`SmkDoc.Domain`)

#### Pattern D1: BaseEntity & AggregateRoot Foundation Kernel
- **Use When:** Inherited by every Domain Entity (`BaseEntity<TId>`) and Aggregate Root (`AggregateRoot<TId>`) in `SmkDoc.Domain`.
- **Do Not Use When:** Read-only DTOs, Value Objects, or Infrastructure persistence tables (`OutboxMessage`, `IdempotencyRecord`).
- **Required Types, Fields & Methods:**
  - `IDomainEvent` (marker interface with `DateTimeOffset OccurredAt`)
  - `IHaveDomainEvents` (`IReadOnlyCollection<IDomainEvent> DomainEvents`, `ClearDomainEvents()`)
  - `IMustHaveTenant` (`TenantId TenantId { get; }`)
  - `BaseEntity<TId>`: `TId Id`, `long Version` (initialized to `1`), `DateTimeOffset CreatedAt`, `DateTimeOffset UpdatedAt`, `SetCreated(now)`, `SetUpdated(now)` (increments `Version++`), `EnsureVersionMatches(expectedVersion)`
  - `AggregateRoot<TId>`: `_domainEvents` list, `AddDomainEvent(IDomainEvent)`

```csharp
public interface IDomainEvent
{
    DateTimeOffset OccurredAt { get; }
}

public interface IHaveDomainEvents
{
    IReadOnlyCollection<IDomainEvent> DomainEvents { get; }
    void ClearDomainEvents();
}

public interface IMustHaveTenant
{
    TenantId TenantId { get; }
}

public abstract class BaseEntity<TId> where TId : struct
{
    public TId Id { get; protected init; }
    public long Version { get; private set; } = 1; // <Why: explicit optimistic concurrency token>
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    protected void SetCreated(DateTimeOffset now)
    {
        CreatedAt = now;
        UpdatedAt = now;
        Version = 1;
    }

    protected void SetUpdated(DateTimeOffset now)
    {
        UpdatedAt = now;
        Version++; // <Why: advance concurrency token on every state mutation>
    }

    public void EnsureVersionMatches(long expectedVersion)
    {
        if (Version != expectedVersion)
            throw new ConcurrencyVersionMismatchException(Version, expectedVersion); // <Why: Phase 1 explicit concurrency check>
    }
}

public abstract class AggregateRoot<TId> : BaseEntity<TId>, IHaveDomainEvents where TId : struct
{
    private readonly List<IDomainEvent> _domainEvents = [];
    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    protected void AddDomainEvent(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);
    public void ClearDomainEvents() => _domainEvents.Clear(); // <Why: called by OutboxSaveChangesInterceptor after harvesting>
}
```

---

#### Pattern D2: Strongly-Typed ID (`readonly record struct`) & Self-Validating Value Object (`sealed record class`)
- **Use When:**
  - **Strongly-Typed ID:** Every entity primary/foreign key (`TenantId`, `TemplateId`, `DocumentId`, `DocumentJobId`).
  - **Value Object:** Strictly for domain scalars with **non-trivial formatting, normalization, regex, or structured multi-field invariants** (`TemplateSlug`, `EmailAddress`, `DatasetAlias`, `Sha256Hash`, `TenantQuota`).
- **Do Not Use When:**
  - **No Value Object Explosion:** Do **NOT** create wrapper Value Object classes for plain display strings (`Name`, `Category`, `Description`, `ChangeNote`); use standard `string` validated by `Guard.NotNullOrWhiteSpace` and FluentValidation.
  - Never use `record struct` for validated strings/scalars (C# permits `default(TStruct)` which bypasses constructors and leaves `Value` null).
- **Required Fields & Methods:**
  - Strongly-Typed ID: `Guid Value`, `static New()` using `Guid.CreateVersion7()`, `explicit operator Guid` and `explicit operator {Entity}Id`, `ToString()`
  - Value Object: `private` constructor, `string Value { get; }`, `static Create(string? raw)`, `[GeneratedRegex(..., matchTimeoutMilliseconds: 100)]`, `ToString() => Value`

```csharp
// 1. Strongly-Typed Identifier (Zero heap allocation, time-ordered UUIDv7)
public readonly record struct TemplateId(Guid Value)
{
    public static TemplateId New() => new(Guid.CreateVersion7()); // <Why: UUIDv7 prevents PostgreSQL B-tree index fragmentation>
    public static explicit operator Guid(TemplateId id) => id.Value;
    public static explicit operator TemplateId(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}

// 2. Self-Validating Value Object (Parse, Don't Validate)
public sealed partial record TemplateSlug
{
    private TemplateSlug(string value) => Value = value; // <Why: private ctor forces all callers through Create() invariant checks>
    public string Value { get; }

    public static TemplateSlug Create(string? raw)
    {
        // STEP 1: Fail-fast null/empty guard
        if (string.IsNullOrWhiteSpace(raw))
            throw DomainValidationException.Required(nameof(TemplateSlug));

        // STEP 2: Canonical normalization before pattern matching
        var normalized = raw.Trim().ToLowerInvariant();
        if (normalized.Length > 100 || !SlugRegex().IsMatch(normalized))
            throw DomainValidationException.InvalidFormat(nameof(TemplateSlug), normalized);

        // STEP 3: Return immutable validated instance
        return new(normalized);
    }

    [GeneratedRegex(@"^[a-z0-9]+(?:-[a-z0-9]+)*$", RegexOptions.Compiled, matchTimeoutMilliseconds: 100)] // <Why: timeout prevents ReDoS>
    private static partial Regex SlugRegex();

    public override string ToString() => Value;
}
```

---

#### Pattern D3: Rich Domain Aggregate Root & 4-Step Mutation Verb
- **Use When:** Modeling transactional consistency roots (`Tenant`, `Template`, `DocumentJob`, `ApiKey`, `User`, `DataConnection`, `Dataset`, `Document`).
- **Do Not Use When:** Simple child entities that are never loaded independently (mutate children exclusively through methods on their parent Aggregate Root).
- **Required Fields & Methods:**
  - `private {Aggregate}()` parameterless constructor for EF Core materialization
  - Private backing collections (`private readonly List<{Child}> _items = [];`) exposed as `IReadOnlyCollection<{Child}>`
  - `public static {Aggregate} Create(...)` static factory setting initial state, calling `SetCreated(now)`, and emitting `{Aggregate}CreatedDomainEvent`
  - Expressive domain mutation verbs (`PublishVersion`, `Suspend`, `UpdateDetails`) executing the 4-Step Domain Mutation Cadence

```csharp
public sealed class Template : AggregateRoot<TemplateId>, IMustHaveTenant
{
    private readonly List<TemplateVersion> _versions = [];
    private Template() { } // <Why: required by EF Core materialization; never callable by application code>

    public TenantId TenantId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public TemplateSlug Slug { get; private set; } = null!;
    public int? PublishedVersionNumber { get; private set; } // <Why: scalar pointer avoids circular FK while enabling O(1) active version lookup>
    public bool IsActive { get; private set; }
    public IReadOnlyCollection<TemplateVersion> Versions => _versions.AsReadOnly();

    public static Template Create(TenantId tenantId, string name, TemplateSlug slug, DateTimeOffset now)
    {
        Guard.NotNullOrWhiteSpace(name, nameof(name));
        var template = new Template
        {
            Id = TemplateId.New(),
            TenantId = tenantId,
            Name = name.Trim(),
            Slug = slug,
            IsActive = true
        };
        template.SetCreated(now);
        template.AddDomainEvent(new TemplateCreatedDomainEvent(template.Id, tenantId, slug.Value, now));
        return template;
    }

    public void PublishVersion(int versionNumber, long expectedVersion, DateTimeOffset now)
    {
        // STEP 1: Parameter & Concurrency Token Guard (Applied strictly on collaborative authoring entities)
        EnsureVersionMatches(expectedVersion); // <Why: fail with 412 before mutating state if version drifted>

        // STEP 2: Aggregate State Precondition Guard
        if (!IsActive)
            throw new BusinessRuleViolationException("Cannot publish a version for an inactive template.", ErrorCodes.TemplateInactive);

        var target = _versions.SingleOrDefault(v => v.VersionNumber == versionNumber)
            ?? throw new DomainValidationException($"Version {versionNumber} does not exist.");

        // STEP 3: Encapsulated State Mutation & Version Token Increment
        foreach (var currentPublished in _versions.Where(v => v.Status == TemplateVersionStatus.Published))
            currentPublished.Archive(now); // <Why: guarantee at most 1 Published version per Template>

        target.MarkPublished(now);
        PublishedVersionNumber = versionNumber;
        SetUpdated(now);

        // STEP 4: Domain Event Registration (harvested into Outbox on commit)
        AddDomainEvent(new TemplatePublishedDomainEvent(Id, TenantId, Slug.Value, versionNumber, now));
    }
}
```

---

### 2.2 Application Layer Patterns (`SmkDoc.Application`)

#### Pattern A1: CQRS Command Handlers (Create vs. Mutate Archetypes via `MediatR`)
- **Use When:** Implementing state-changing business actions in `SmkDoc.Application/Features/{Module}/{SliceName}/`.
- **Do Not Use When:** Read-only queries (use Pattern A2) or calling one Handler from another (`ISender` injection in Handlers is forbidden).
- **Required Types, Fields & Methods:**
  - `{Verb}{Entity}Command` (`sealed record` implementing `IRequest<{Entity}Dto>`, plus `IIdempotentCommand` on M2M document/job creation commands)
  - `{Verb}{Entity}CommandValidator` (`sealed class` inheriting `AbstractValidator<TCommand>`)
  - `{Verb}{Entity}CommandHandler` (`sealed class` with C# 14 Primary Constructor $\le 5$ dependencies, linear `Handle(TCommand command, CancellationToken ct)` $\le 35$ LOC, Nesting Depth $\le 2$, Cognitive Complexity $\le 15$)

```csharp
// ARCHETYPE 1: Create Command Handler (Resolves ITenantContext, normalizes VOs before uniqueness query)
public sealed record CreateTemplateCommand(
    string Name,
    string Slug,
    Stream ContentStream,
    string FileName) : IRequest<TemplateDto>;

public sealed class CreateTemplateCommandHandler(
    ITenantContext tenantContext,
    ITemplateRepository templateRepository,
    IStoragePort storagePort,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<CreateTemplateCommand, TemplateDto>
{
    public async Task<TemplateDto> Handle(CreateTemplateCommand command, CancellationToken ct)
    {
        // STEP 1: Parse & Normalize (Extract ambient TenantId and construct Value Objects first)
        var tenantId = tenantContext.GetRequiredTenantId(); // <Why: fail-fast if middleware was bypassed>
        var slug = TemplateSlug.Create(command.Slug); // <Why: normalize before querying DB uniqueness>

        // STEP 2: Ensure Preconditions (Query repository using normalized Value Object)
        if (await templateRepository.ExistsBySlugAsync(tenantId, slug, ct))
            throw ConflictException.DuplicateSlug(slug.Value);

        // STEP 3: Mutate & Spool External I/O (Upload to MinIO BEFORE opening DB transaction)
        var now = timeProvider.GetUtcNow();
        var template = Template.Create(tenantId, command.Name, slug, now);
        var ext = Path.GetExtension(command.FileName).ToLowerInvariant();
        var storageKey = $"tenants/{tenantId.Value:D}/templates/{template.Id.Value:D}/v1/template{ext}";
        await storagePort.UploadAsync(StorageBuckets.Templates, storageKey, command.ContentStream, ct);
        template.AddInitialDraftVersion(storageKey, TemplateFormat.FromFileName(command.FileName), now);

        // STEP 4: Atomic Commit & Compensating MinIO Cleanup (< 5ms DB transaction)
        templateRepository.Add(template);
        try
        {
            await unitOfWork.CommitAsync(ct);
        }
        catch
        {
            await storagePort.DeleteAsync(StorageBuckets.Templates, storageKey, CancellationToken.None); // <Why: prevent orphan MinIO object if DB commit fails>
            throw;
        }
        return template.ToDto();
    }
}

// ARCHETYPE 2: Mutate/Delete Command Handler (Boundary accepts raw Guid so SmkDoc.Api never references SmkDoc.Domain)
public sealed record PublishTemplateVersionCommand(
    Guid TemplateId,
    int VersionNumber,
    long ExpectedVersion) : IRequest<TemplateDto>;

// ARCHETYPE 3: Idempotent M2M Creation Command (Implements IIdempotentCommand for IdempotencyBehavior)
public interface IIdempotentCommand
{
    string IdempotencyKey { get; }
    string PayloadFingerprint { get; } // <Why: SHA-256 hex of canonical request payload to detect key reuse with different body>
}

public sealed record GenerateDocumentCommand(
    string TemplateSlug,
    string DocumentRef,
    string OutputFormat,
    ReadOnlyMemory<byte> VariablesUtf8Json,
    string IdempotencyKey,
    string PayloadFingerprint) : IRequest<GenerateDocumentDto>, IIdempotentCommand;

public sealed class PublishTemplateVersionCommandHandler(
    ITemplateRepository templateRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<PublishTemplateVersionCommand, TemplateDto>
{
    public async Task<TemplateDto> Handle(PublishTemplateVersionCommand command, CancellationToken ct)
    {
        // STEP 1: Wrap Strongly-Typed ID & Load Aggregate Root (EF Query Filter + RLS enforce tenant isolation)
        var templateId = new TemplateId(command.TemplateId);
        var template = await templateRepository.FindByIdWithVersionsAsync(templateId, ct)
            ?? throw NotFoundException.For<Template>(command.TemplateId); // <Why: 404 for missing or cross-tenant ID (Anti-Enumeration)>

        // STEP 2: Execute Domain Verb (checks ExpectedVersion, mutates state, increments Version, emits DomainEvent)
        template.PublishVersion(command.VersionNumber, command.ExpectedVersion, timeProvider.GetUtcNow());

        // STEP 3: Commit tracked changes + Outbox event atomically (NEVER call repository.Update on tracked entity)
        await unitOfWork.CommitAsync(ct);
        return template.ToDto();
    }
}
```

---

#### Pattern A2: CQRS Query Handler (ReadModel Projection Flow)
- **Use When:** Any read-only operation (get by ID, offset paginated catalog, or cursor paginated stream).
- **Do Not Use When:** Never inject `I{Aggregate}Repository` or `IUnitOfWork` into a Query Handler.
- **Required Types & Methods:**
  - `Get{Entity}ByIdQuery` / `List{Entities}Query` (`sealed record : IRequest<TDto>` accepting raw `Guid` at the boundary)
  - `Get{Entity}ByIdQueryHandler` injecting `I{Module}ReadModel`

```csharp
public sealed record GetTemplateByIdQuery(Guid TemplateId) : IRequest<TemplateDto>;

public sealed class GetTemplateByIdQueryHandler(
    ITemplateReadModel templateReadModel) : IRequestHandler<GetTemplateByIdQuery, TemplateDto>
{
    public async Task<TemplateDto> Handle(GetTemplateByIdQuery query, CancellationToken ct) =>
        await templateReadModel.FindByIdAsync(new TemplateId(query.TemplateId), ct)
            ?? throw NotFoundException.For<Template>(query.TemplateId); // <Why: zero entity materialization; direct DTO projection>
}
```

---

#### Pattern A3: Ordered MediatR Pipeline Behavior Chain (`IPipelineBehavior<TRequest, TResponse>`)
- **Use When:** Enforcing cross-cutting concerns globally across all Commands and Queries in `SmkDoc.Application/Common/Behaviors/`.
- **Mandatory Registration Order in `DependencyInjection.cs` (Outer $\rightarrow$ Inner):**
  1. `LoggingBehavior<,>`
  2. `TenantGuardBehavior<,>`
  3. `ValidationBehavior<,>`
  4. `IdempotencyBehavior<,>`
- **Required Interfaces & Methods:**
  - `IIdempotentCommand` (`string IdempotencyKey { get; }`, `string PayloadFingerprint { get; }`)
  - `ValidationBehavior<TRequest, TResponse>` injecting `IEnumerable<IValidator<TRequest>>`
  - `IdempotencyBehavior<TRequest, TResponse>` injecting `IIdempotencyStore` and `ITenantContext`

```csharp
public sealed class ValidationBehavior<TRequest, TResponse>(
    IEnumerable<IValidator<TRequest>> validators) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken ct)
    {
        // STEP 1: Fast-path exit when no validators are registered for TRequest
        if (!validators.Any())
            return await next();

        // STEP 2: Execute pure in-memory validators sequentially without Task.WhenAll allocation
        var context = new ValidationContext<TRequest>(request);
        var failures = new List<ValidationFailure>();
        foreach (var validator in validators)
        {
            var result = await validator.ValidateAsync(context, ct);
            if (!result.IsValid)
                failures.AddRange(result.Errors);
        }

        // STEP 3: Fail-fast with 422 before hitting Idempotency or Database
        if (failures.Count > 0)
            throw ValidationException.FromFluentFailures(failures); // <Why: maps to RFC 9457 422 JSON Pointer errors>

        return await next();
    }
}
```

---

#### Pattern A4: Cohesive Stateless Application Engine
- **Use When:** Encapsulating complex multi-step business orchestration shared across multiple Handlers or Background Workers (e.g., `IDataBindingEngine`, `IDocumentSynthesizer` in `SmkDoc.Application/Features/Rendering/Abstractions/`).
- **Do Not Use When:** Never create a 1:1 pass-through wrapper around a single Repository.
- **Required Contract:** Defined in `Features/{Module}/Abstractions/`, registered as `Scoped` (or `Singleton` if 100% pure), taking explicit inputs and returning an immutable result record.

```csharp
public sealed record SynthesizedArtifact(
    string StorageKey,
    long FileSizeBytes,
    string Sha256Hex,
    int RenderDurationMs);

public interface IDocumentSynthesizer
{
    Task<SynthesizedArtifact> SynthesizeAndUploadAsync(
        TenantId tenantId,
        PublishedTemplateManifest templateManifest,
        string boundDataJson,
        OutputFormat outputFormat,
        CancellationToken ct);
}
```

---

### 2.3 Infrastructure Layer Patterns (`SmkDoc.Infrastructure`)

#### Pattern I1: Split Persistence Adapter (Write Repository vs. ReadModel + `IUnitOfWork`)
- **Use When:** Implementing data access in `SmkDoc.Infrastructure/Persistence/`.
- **Required Methods & Semantics:**
  - `I{Aggregate}Repository`: `FindBy*Async` returns `Task<T?>` (tracked); `ExistsBy*Async` returns `Task<bool>`; `Add(T)` and `Remove(T)` are synchronous `void`. **Never** expose `Update(T)` or `SaveChangesAsync`.
  - `I{Feature}ReadModel`: All queries MUST use `.AsNoTracking()` and project directly to `*Dto` via `.Select(...)` (or Dapper).
  - `UnitOfWork.CommitAsync(ct)`: Calls `dbContext.SaveChangesAsync(ct)` and translates `DbUpdateConcurrencyException` $\rightarrow$ `PreconditionFailedException` (412) and PostgreSQL Unique Violation (`23505`) $\rightarrow$ `ConflictException` (409).

```csharp
public sealed class UnitOfWork(AppDbContext dbContext) : IUnitOfWork
{
    public async Task<int> CommitAsync(CancellationToken ct)
    {
        try
        {
            // STEP 1: Persist tracked aggregate mutations + Outbox messages in one ACID transaction
            return await dbContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            // STEP 2: Phase 2 commit-time concurrency race translation
            throw PreconditionFailedException.VersionMismatch(ex); // <Why: mid-flight concurrent update maps to HTTP 412>
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pgEx)
        {
            // STEP 3: Database unique constraint race translation
            throw ConflictException.FromUniqueConstraint(pgEx.ConstraintName, pgEx); // <Why: race condition on unique index maps to HTTP 409>
        }
    }
}
```

---

#### Pattern I2: Strategy + `FrozenDictionary` Factory Pattern
- **Use When:** Selecting a concrete implementation by discriminator at runtime (`IRenderEngine` by `TemplateFormat`: `Html`/`Docx`/`Xlsx`; `ISqlDriverStrategy` by `DatabaseProvider`: `PostgreSql`/`MySql`/`SqlServer`).
- **Required Fields & Methods:**
  - Strategy interface exposes discriminator property (`TemplateFormat SupportedFormat { get; }`)
  - Factory constructor accepts `IEnumerable<TStrategy>` from DI and caches `.ToFrozenDictionary(x => x.SupportedFormat)`

```csharp
public interface IRenderEngine
{
    TemplateFormat SupportedFormat { get; }
    Task<Stream> RenderAsync(Stream templateStream, string boundDataJson, OutputFormat outputFormat, CancellationToken ct);
}

public sealed class RenderEngineFactory(IEnumerable<IRenderEngine> engines) : IRenderEngineFactory
{
    private readonly FrozenDictionary<TemplateFormat, IRenderEngine> _engines =
        engines.ToFrozenDictionary(e => e.SupportedFormat); // <Why: O(1) zero-lock lookup across concurrent requests>

    public IRenderEngine GetEngine(TemplateFormat format) =>
        _engines.TryGetValue(format, out var engine)
            ? engine
            : throw new BusinessRuleViolationException($"Unsupported format '{format.Name}'.", ErrorCodes.UnsupportedFormat);
}
```

---

#### Pattern I3: Resilient Outbound Streaming Adapter (`ResponseDisposingStream` & SSRF Guard)
- **Use When:** Implementing HTTP or TCP outbound adapters (`GotenbergPdfRenderer`, `WebhookDispatcher`, `SqlExecutorService`).
- **Required 4-Step Execution Cadence:**
  1. **Outbound SSRF Guard:** Validate target host/IP via `IConnectionHostValidator` (when connecting to user-configured hosts).
  2. **Headers-First Dispatch:** Send request with `HttpCompletionOption.ResponseHeadersRead` (never buffer entire response body in `HttpClient`).
  3. **Safe Status Mapping:** Translate non-2xx responses into `ExternalServiceException` without leaking internal host IPs or stack traces.
  4. **Deterministic Stream Disposal:** Wrap the response stream in `ResponseDisposingStream` (or spool into `HybridSpoolStream`) so `HttpResponseMessage` disposes when the stream closes.

```csharp
public sealed class GotenbergPdfRenderer(HttpClient httpClient) : IPdfRenderer
{
    public async Task<Stream> RenderHtmlToPdfAsync(Stream htmlStream, CancellationToken ct)
    {
        // STEP 1: Build multipart form payload from pooled stream without byte[] allocation
        using var form = new MultipartFormDataContent();
        form.Add(new StreamContent(htmlStream, bufferSize: 65_536), "files", "index.html");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/forms/chromium/convert/html") { Content = form };

        // STEP 2: Dispatch with ResponseHeadersRead to prevent LOH response buffering
        var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);

        // STEP 3: Classify upstream failure and dispose response immediately on error
        if (!response.IsSuccessStatusCode)
        {
            response.Dispose();
            throw new ExternalServiceException("Gotenberg rendering engine failed.", ErrorCodes.RenderEngineUnavailable);
        }

        // STEP 4: Transfer HttpResponseMessage disposal ownership to the returned stream
        var contentStream = await response.Content.ReadAsStreamAsync(ct);
        return new ResponseDisposingStream(contentStream, response); // <Why: ensures socket returns to pool when caller disposes stream>
    }
}
```

---

#### Pattern I4: Options Pattern with Fail-Fast Startup Validation
- **Use When:** Binding configuration sections (`GotenbergOptions`, `MinioOptions`, `RedisOptions`, `JwtOptions`, `EgressPolicyOptions`).
- **Required Structure:** `public const string SectionName`, DataAnnotation attributes (`[Required]`, `[Range]`, `[Url]`), registered with `.BindConfiguration(...).ValidateDataAnnotations().ValidateOnStart()`.

```csharp
public sealed class GotenbergOptions
{
    public const string SectionName = "Gotenberg";

    [Required, Url]
    public string BaseUrl { get; init; } = string.Empty;

    [Range(1, 32)]
    public int MaxConcurrentRenders { get; init; } = 4;

    [Range(5, 120)]
    public int TimeoutSeconds { get; init; } = 30;
}

// In Infrastructure DI Installer:
services.AddOptions<GotenbergOptions>()
    .BindConfiguration(GotenbergOptions.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart(); // <Why: fail-fast on container boot rather than failing mid-request>
```

---

#### Pattern I5: Transactional Outbox Interceptor & Idempotent Notification Handler
- **Use When:** Harvesting `IDomainEvent` items during `SaveChangesAsync` into `outbox_messages` and processing them asynchronously.
- **Required Types & Methods:**
  - `OutboxSaveChangesInterceptor` overriding `SavingChangesAsync`
  - `OutboxMessage` entity (`Id`, `EventType`, `PayloadJson`, `OccurredAt`, `ProcessedAt`, `Error`)
  - `INotificationHandler<TDomainEvent>` implementations (must be idempotent)

```csharp
public sealed class OutboxSaveChangesInterceptor : SaveChangesInterceptor
{
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken ct = default)
    {
        if (eventData.Context is not AppDbContext dbContext)
            return base.SavingChangesAsync(eventData, result, ct);

        // STEP 1: Harvest all pending Domain Events from tracked Aggregate Roots
        var aggregates = dbContext.ChangeTracker
            .Entries<IHaveDomainEvents>()
            .Where(e => e.Entity.DomainEvents.Count > 0)
            .Select(e => e.Entity)
            .ToList();

        var outboxMessages = aggregates
            .SelectMany(a => a.DomainEvents)
            .Select(OutboxMessage.FromDomainEvent)
            .ToList();

        // STEP 2: Clear events from aggregates to prevent duplicate harvesting on subsequent saves
        foreach (var aggregate in aggregates)
            aggregate.ClearDomainEvents();

        // STEP 3: Enlist OutboxMessage rows in the exact same ACID transaction
        if (outboxMessages.Count > 0)
            dbContext.OutboxMessages.AddRange(outboxMessages); // <Why: guarantees zero dual-write drift between state and events>

        return base.SavingChangesAsync(eventData, result, ct);
    }
}
```

---

### 2.4 Presentation & Host Layer Patterns (`SmkDoc.Api` & `SmkDoc.Worker`)

#### Pattern P1: Thin 3-Step API Controller Dispatcher & Wire Envelope Archetypes
- **Use When:** Every HTTP endpoint in `SmkDoc.Api/Controllers/{Module}/`.
- **Required Types & Structure:**
  - Wire Envelopes (`SmkDoc.Api/Contracts/Common/`): `ApiResponse<T>(T Data)`, `PagedApiResponse<T>(IReadOnlyList<T> Data, PaginationMeta Meta)`, `CursorPagedApiResponse<T>(IReadOnlyList<T> Data, CursorPaginationMeta Meta)`.
  - Controller class: `sealed`, decorated with `[ApiController]`, `[Route("api/v1/...")]`, `[Authorize(Policy = ...)]`, `[Produces(MediaTypeNames.Application.Json)]`, injecting `ISender sender` only.
  - Every action declares its typed OpenAPI success contract (`[ProducesResponseType<...>(StatusCodes.Status2xx)]`) and follows the 3-Step Controller Cadence ($\le 5$ executable statements):
    1. **Explicit Input Translation** (instantiate Command/Query into a local variable; bind `[FromIfMatch] long expectedVersion` for collaborative mutations).
    2. **MediatR Dispatch** (`var result = await sender.Send(command, ct);`).
    3. **Envelope & Header Return** (`200 OK`, `201 CreatedAtAction`, `202 AcceptedAtAction`, `200 FileStreamResult`, or `204 NoContent` per `06-conventions.md` Section 5.1).

```csharp
// 1. Canonical Wire Envelope Records & Automatic ETag Contract (SmkDoc.Api/Contracts/Common/ApiEnvelopes.cs)
public interface IVersionedDto { long Version { get; } } // <Why: ETagResponseFilter automatically emits ETag: "v{Version}" for any ApiResponse<IVersionedDto>>
public sealed record ApiResponse<T>(T Data);

public sealed record PaginationMeta(
    int Page, int PageSize, long TotalCount, int TotalPages, bool HasNextPage, bool HasPreviousPage);

public sealed record PagedApiResponse<T>(IReadOnlyList<T> Data, PaginationMeta Meta)
{
    public static PagedApiResponse<T> From(PagedResult<T> result) => new(
        result.Items,
        new PaginationMeta(result.Page, result.PageSize, result.TotalCount, result.TotalPages,
            result.Page < result.TotalPages, result.Page > 1));
}

// 2. Thin Controller Showing All 5 Canonical Return Archetypes (200, 201, 202, FileStream, 204)
[ApiController]
[Route("api/v1/templates")]
[Authorize(Policy = AuthorizationPolicies.CanManageTemplates)]
[Produces(MediaTypeNames.Application.Json)]
public sealed class TemplatesController(ISender sender) : ControllerBase
{
    // ARCHETYPE A: 201 Created + Location (ETag "v1" emitted automatically by ETagResponseFilter)
    [HttpPost]
    [ProducesResponseType<ApiResponse<TemplateDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromForm] CreateTemplateRequest request, CancellationToken ct)
    {
        await using var stream = request.File.OpenReadStream();
        var command = new CreateTemplateCommand(request.Name, request.Slug, stream, request.File.FileName);
        var result = await sender.Send(command, ct);
        return CreatedAtAction(nameof(GetById), new { id = result.Id }, new ApiResponse<TemplateDto>(result));
    }

    // ARCHETYPE B: 200 OK Single / Mutate (Pass raw Guid so SmkDoc.Api never references SmkDoc.Domain)
    [HttpPost("{id:guid}:publish")]
    [ProducesResponseType<ApiResponse<TemplateDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Publish(
        [FromRoute] Guid id,
        [FromIfMatch] long expectedVersion,
        [FromBody] PublishTemplateRequest request,
        CancellationToken ct)
    {
        var command = new PublishTemplateVersionCommand(id, request.VersionNumber, expectedVersion);
        var result = await sender.Send(command, ct);
        return Ok(new ApiResponse<TemplateDto>(result));
    }

    // ARCHETYPE C: 200 OK Paginated Collection
    [HttpGet]
    [ProducesResponseType<PagedApiResponse<TemplateSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] ListTemplatesQuery query, CancellationToken ct)
    {
        var result = await sender.Send(query, ct);
        return Ok(PagedApiResponse<TemplateSummaryDto>.From(result));
    }

    // ARCHETYPE D: 202 Accepted Async Job + Location + Retry-After (on DocumentJobsController)
    // Response.Headers.RetryAfter = "2";
    // return AcceptedAtAction(nameof(GetById), new { id = job.Id }, new ApiResponse<DocumentJobStatusDto>(job));

    // ARCHETYPE E: 204 No Content on Delete (or File(stream, contentType, fileName) on Binary Download)
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete([FromRoute] Guid id, CancellationToken ct)
    {
        await sender.Send(new DeleteTemplateCommand(id), ct);
        return NoContent();
    }
}
```

---

#### Pattern P2: Scoped BackgroundService Worker Loop (`IServiceScopeFactory` + `ITenantScope`)
- **Use When:** Implementing long-running background workers in `SmkDoc.Worker/Workers/` (`DocumentJobWorker`, `OutboxRelayWorker`, `RetentionCleanupWorker`).
- **Required Structure:** `BackgroundService` (`Singleton`) injecting `IServiceScopeFactory`; creates a fresh `AsyncServiceScope` per claimed job, initializes `ITenantScope.BeginTenant(tenantId, ...)`, and wraps execution in a boundary `try/catch` so a failed job never crashes the worker process.

```csharp
public sealed partial class DocumentJobWorker(
    IServiceScopeFactory scopeFactory,
    IDocumentJobQueue jobQueue,
    TimeProvider timeProvider,
    ILogger<DocumentJobWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            // STEP 1: Claim next due job atomically via IDocumentJobQueue (SECURITY DEFINER fn_claim_next_document_job)
            var claimed = await jobQueue.TryClaimNextJobAsync(stoppingToken);
            if (claimed is null)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500), timeProvider, stoppingToken);
                continue;
            }

            try
            {
                // STEP 2: Create an isolated DI scope per claimed job (prevents Captive Dependencies)
                await using var scope = scopeFactory.CreateAsyncScope();

                // STEP 3: Explicitly initialize ambient TenantId for EF Global Query Filters & PostgreSQL RLS
                var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>();
                using var _ = tenantScope.BeginTenant(claimed.Value.TenantId, $"worker:{Environment.MachineName}");

                // STEP 4: Dispatch job execution within the tenant-isolated scope
                var sender = scope.ServiceProvider.GetRequiredService<ISender>();
                await sender.Send(new ProcessClaimedDocumentJobCommand(claimed.Value.JobId), stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                // STEP 5: Log once at worker boundary and classify Terminal vs. Transient retry without killing the host loop
                LogJobExecutionFailed(logger, ex, claimed.Value.JobId);
                await jobQueue.FailOrRescheduleAsync(claimed.Value.JobId, ex, CancellationToken.None);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Background job {JobId} failed during worker execution")]
    private static partial void LogJobExecutionFailed(ILogger logger, Exception ex, Guid jobId);
}
```

</layer_tactical_patterns>

---

## 3. Dependency Injection Lifetimes & Resource Disposal Lifecycle

<di_lifetime_and_lifecycle_standards>

### 3.1 DI Lifetime Matrix: Creation, Disposal, Suitability & Precautions
| DI Lifetime | Creation & Disposal Lifecycle (`IDisposable` / `IAsyncDisposable`) | Best Suited For in `smk-doc-server` | Mandatory Precautions & Pitfalls |
|---|---|---|---|
| **`Singleton`** | **Created:** Once on first resolution (or at startup when using `ValidateOnStart`).<br>**Destroyed:** Disposed automatically by the Root `ServiceProvider` on host shutdown. | - `TimeProvider.System`<br>- `RecyclableMemoryStreamManager`<br>- `HybridCache` & Redis `IConnectionMultiplexer`<br>- `FrozenDictionary` Factories (`RenderEngineFactory`)<br>- `IOptions<T>`<br>- `BackgroundService` hosts | 1. **Must be 100% Thread-Safe** (use immutable state or `FrozenDictionary`).<br>2. **Captive Dependency Ban:** Never inject a `Scoped` service into a `Singleton`.<br>3. Never accumulate unbounded in-memory state. |
| **`Scoped`** | **Created:** Once per HTTP request (`SmkDoc.Api`) or once per `CreateAsyncScope()` (`SmkDoc.Worker`).<br>**Destroyed:** Disposed automatically at the end of the HTTP request or `await using var scope` block. | - `AppDbContext` & `IUnitOfWork`<br>- `ITenantContext` & `ITenantScope`<br>- `I{Aggregate}Repository` & `I{Feature}ReadModel`<br>- MediatR Handlers & Pipeline Behaviors<br>- `IDataBindingEngine` & `IDocumentSynthesizer` | 1. **Not Thread-Safe across concurrent tasks:** Never call `Task.WhenAll` on multiple methods sharing the same scoped `AppDbContext`.<br>2. **Ambient Reset:** Background workers MUST create a new `AsyncServiceScope` for every job. |
| **`Transient`** | **Created:** A new instance on every injection.<br>**Destroyed:** Tracked by the enclosing `Scope` and disposed when that scope ends. | - Stateless FluentValidation `IValidator<T>`<br>- Typed `HttpClient` adapters registered via `AddHttpClient<TInterface, TImpl>()` | 1. **Never resolve `IDisposable` Transients from the Root container** (causes permanent memory leak).<br>2. Never instantiate `new HttpClient()` directly. |

### 3.2 Resource & Stream Disposal Ownership Rules
1. **DI Container Ownership Rule:** Never call `.Dispose()` or wrap an injected constructor service in a `using` block. The DI container that created the service owns its disposal.
2. **Transient Stream Ownership Rule:** When a method creates a temporary stream (`await using var spool = new HybridSpoolStream();`), dispose it with `await using`.
3. **Egress Stream Hand-off Exception:** When a Handler returns a `Stream` to a Controller for `return File(stream, contentType, fileName);`, **DO NOT** wrap the stream in `await using` inside the Controller or Handler—ASP.NET Core `FileStreamResult` takes ownership and disposes the stream after transmitting the HTTP response.
</di_lifetime_and_lifecycle_standards>

---

## 4. Intentionally Prohibited Patterns (Anti-Over-Engineering Firewall)

<prohibited_patterns>
# These patterns are intentionally BANNED in this codebase to prevent complexity bloat and LLM over-engineering.

| Prohibited Pattern | Why It Is Banned Here | Canonical Replacement |
|---|---|---|
| **Generic Repository (`IRepository<T>`)** | Exposes invalid mutations (e.g., `Delete` on append-only logs), encourages bypassing aggregate roots, and hides query inefficiencies. | Explicit, narrow `I{Aggregate}Repository` per Aggregate Root (Pattern I1). |
| **Specification Pattern (`ISpecification<T>`)** | Causes class explosion for simple filters and obscures EF Core LINQ-to-SQL translation and index usage. | Explicit ReadModel methods (`I{Feature}ReadModel`) with typed filter records and `.AsNoTracking().Select(...)` projections (Pattern A2 & I1). |
| **Production Builder Classes (`TemplateBuilder` in `src/`)** | Redundant ceremony in C# 14 where Static Factory Methods + `record` types provide compile-time safety in 10% of the lines. | Static Factory Method `Create(...)` in production (Pattern D3); keep `*Builder` classes strictly in `tests/SmkDoc.Tests/Common/Builders/`. |
| **Pass-Through Service Layer (`*Service`, `*Manager`)** | Duplicates MediatR Handlers with zero added value and violates the 5-tier decomposition in `01-architecture.md`. | MediatR `IRequestHandler<,>` (Pattern A1) + Rich Domain Aggregates (Pattern D3) or Cohesive Engines (Pattern A4). |
| **Ambient Static Context (`TenantContext.Current`, `DateTime.UtcNow`)** | Breaks async thread-safety, hides dependencies, and makes parallel unit testing non-deterministic. | Constructor-injected `ITenantContext` (`Scoped`) and `TimeProvider` (`Singleton`). |
| **Direct Fire-and-Forget (`_ = Task.Run(...)` / in-memory event bus)** | Loses audit/webhook events on pod crash or restart and causes unobserved exceptions. | **Transactional Outbox** (`outbox_messages`, Pattern I5) or durable PostgreSQL `document_jobs` queue. |
</prohibited_patterns>

---

## 5. AI Pattern Guardrails (High-Frequency LLM Pitfalls to Avoid)

<ai_pattern_guardrails>
# Explicit guardrails reinforcing Sections 1–4 against common LLM pattern implementation bugs.

Trap1_CaptiveDependencyInSingleton:
  Symptom: "Injecting `AppDbContext`, `IUnitOfWork`, `ITenantContext`, or any `I*Repository` directly into a `BackgroundService` or `Singleton` class constructor."
  WhyBad: "Traps a scoped dependency inside a singleton lifetime, causing cross-tenant data leakage and concurrent `DbContext` thread-safety crashes (violates Section 3.1 `Singleton` precautions)."
  Guardrail: "Follow Pattern P2: Inject `IServiceScopeFactory` into `BackgroundService` classes, create a fresh `await using var scope = scopeFactory.CreateAsyncScope();` per job iteration, initialize `ITenantScope`, and resolve scoped services inside the scope."

Trap2_ParallelCallsOnSameScopedDbContext:
  Symptom: "Running `await Task.WhenAll(repo.FindA(ct), repo.FindB(ct))` using repositories or read models backed by the same scoped `AppDbContext`."
  WhyBad: "EF Core `DbContext` is NOT thread-safe; concurrent operations on the same scoped instance throw `InvalidOperationException` at runtime (violates Section 3.1 `Scoped` precautions)."
  Guardrail: "Await repository and read-model calls sequentially within the same request scope, or combine them into a single ReadModel projection query."

Trap3_WrongPipelineBehaviorOrder:
  Symptom: "Registering `IdempotencyBehavior` before `TenantGuardBehavior` or `ValidationBehavior` in DI."
  WhyBad: "Persists malformed (422) or unauthorized requests into the idempotency table, locking out valid retries with the same `Idempotency-Key` (violates Pattern A3)."
  Guardrail: "Always register MediatR pipeline behaviors in exact order: `1. Logging` -> `2. TenantGuard` -> `3. Validation` -> `4. Idempotency`."

Trap4_RawIConfigurationInjection:
  Symptom: "Injecting `IConfiguration` into a Handler, Engine, or Adapter and calling `configuration[\"Section:Key\"]`."
  WhyBad: "Defers configuration typos and missing environment variables to runtime failures during live traffic (violates Pattern I4)."
  Guardrail: "Follow Pattern I4: Define a strongly-typed `sealed class *Options` with DataAnnotations, register it with `.ValidateDataAnnotations().ValidateOnStart()`, and inject `IOptions<TOptions>`."

Trap5_SwitchCaseEngineSprawlInHandlers:
  Symptom: "Writing `switch (templateFormat)` or `if (provider == \"Postgres\")` inside a Command/Query Handler to run format-specific rendering or SQL execution."
  WhyBad: "Violates the Open-Closed Principle and bloats Handlers beyond the 35 LOC / 5 dependency ceiling (violates Pattern I2)."
  Guardrail: "Follow Pattern I2: Implement format-specific logic as an `IRenderEngine` or `ISqlDriverStrategy` in `Infrastructure` and resolve it via `IRenderEngineFactory` or `ISqlDriverFactory` (backed by `FrozenDictionary`)."

Trap6_InProcessEventDispatchBeforeCommit:
  Symptom: "Calling `publisher.Publish(domainEvent)` or sending a webhook HTTP request inside a Command Handler before `unitOfWork.CommitAsync(ct)` succeeds."
  WhyBad: "Causes ghost notifications and premature cache eviction if the database commit subsequently fails or rolls back (violates Pattern I5)."
  Guardrail: "Follow Pattern D3 & Pattern I5: Register domain events via `entity.AddDomainEvent(...)` inside the Aggregate Root method. Let `OutboxSaveChangesInterceptor` persist them atomically during `unitOfWork.CommitAsync(ct)` for asynchronous relay."

Trap7_DisposingStreamReturnedToFileResult:
  Symptom: "Wrapping a `Stream` in `await using var stream = ...` inside a Controller action that returns `File(stream, contentType, fileName)`."
  WhyBad: "Disposes and closes the stream before ASP.NET Core finishes writing the response body to the client socket, causing `ObjectDisposedException` mid-download (violates Section 3.2 Rule 3)."
  Guardrail: "Do NOT `await using` a stream handed off to `Controller.File(stream, ...)`. Wrap upstream HTTP responses in `ResponseDisposingStream` (Pattern I3) and let ASP.NET Core `FileStreamResult` dispose the stream when transmission completes."

Trap8_GenericRepositoryAndSpecificationOverEngineering:
  Symptom: "Introducing `IRepository<TEntity>`, `ISpecification<TEntity>`, or production `*Builder` classes when adding a new feature."
  WhyBad: "Introduces prohibited over-engineering, obscures SQL query performance, and violates aggregate boundary encapsulation (violates Section 4 `Prohibited Patterns`)."
  Guardrail: "Follow Pattern I1 & Pattern D3: Define only narrow aggregate methods on `I{Aggregate}Repository` for writes, use `I{Feature}ReadModel` with `.AsNoTracking().Select(...)` for reads, and use Static Factory Methods `Create(...)` on entities."
</ai_pattern_guardrails>
