# Playbook 01 — Backend Vertical Feature Slice (Domain -> Application -> Api)

<scope>
DocumentId: playbook-01-backend-feature-slice
Role: Authoritative execution guide for building any backend feature slice (Domain Aggregate/VO, CQRS Command/Query Handler, FluentValidation Validator, and Thin API Controller).
CompanionContracts: `../contracts/domain-model-and-schema.md`, `../contracts/api-wire-and-errors.md`
</scope>

---

## 1. Solution Topology, 5 Symmetric Modules & 3-Zone Interface Placement

Organize all layers symmetrically into 5 Bounded Contexts: `Tenancy`, `Identity`, `Authoring`, `Integration`, `Rendering`. Prohibit vague catch-all folders (`Helpers/`, `Utils/`, `Managers/`, `Services/`, `Wrappers/`).

```text
backend-v2/src/
├── SmkDoc.Domain/{Common | Tenancy | Identity | Authoring | Integration | Rendering}/
├── SmkDoc.Application/
│   ├── Common/{Behaviors | Exceptions | Interfaces | Models}/       # PagedResult<T>, CursorPagedResult<T>
│   └── Features/{Module}/{Abstractions | {SliceName}}/              # Command/Query + Validator + Handler + Dto
├── SmkDoc.Infrastructure/{Persistence | Messaging | Notifications | Caching | Storage | Rendering | ExternalData | Security}/
├── SmkDoc.Api/{Controllers/{Module} | Contracts/{Module} | Middleware | Filters | Binders | Extensions}/
└── SmkDoc.Worker/{Workers | Program.cs}
```

| Interface Zone | Exact Physical Path | Permitted Scope |
|---|---|---|
| **Zone 1: Write Repositories** | `SmkDoc.Domain/{Module}/I{Aggregate}Repository.cs` | Aggregate Root writes consumed strictly by owning-module Command Handlers. |
| **Zone 2: Module Contracts** | `SmkDoc.Application/Features/{Module}/Abstractions/` | `I{Module}ReadModel`, cohesive Engines (`IDataBindingEngine`, `IDocumentSynthesizer`), narrow cross-module readers (`ITenantQuotaReader`, `ITenantStatusReader`, `IPublishedTemplateReader`, `IDatasetExecutionPort`). |
| **Zone 3: Platform Ports** | `SmkDoc.Application/Common/Interfaces/` | Technology-agnostic infra ports ONLY: `ITenantContext`, `ITenantScope`, `IUnitOfWork`, `IIdempotencyScope`, `IStoragePort`, `IDocumentJobQueue`, `IEventBus`, `IEmailSender`, `IWebhookDispatcher`. |

---

## 2. Layer Dependency Law & API Primitive Boundary

- **Strict Inward Direction:** `Api` / `Worker` -> `Infrastructure` (DI Composition Root `Program.cs` / `Extensions/` only) -> `Application` -> `Domain` (pure BCL only; zero NuGet/ORM/MediatR refs).
- **Zero `Api -> Domain` Coupling:** Commands and Queries accept primitive `Guid` identifiers at the Application boundary; Handlers construct Strongly-Typed IDs (`new TemplateId(command.TemplateId)`) in Step 1. Unwrap `IFormFile` into `(Stream ContentStream, string FileName)` in Controllers. Never return Domain Entities from Handlers (map to immutable `*Dto` records via `extension(T)` `{Aggregate}Mappings`).
- **Cross-Module Isolation:** Module A never injects Module B's Write Repository; read synchronously via Module B's `Abstractions/` port or react asynchronously via Outbox `IDomainEvent`.

---

## 3. Domain Model Golden Skeletons (`SmkDoc.Domain`)

- **Value Object vs. Primitive:** Create `sealed partial record` VOs ONLY for formatted/normalized/composite scalars (`TemplateSlug`, `EmailAddress`, `DatasetAlias`, `Sha256Hash`, `TenantQuota`). Use plain `string` + `Guard.NotNullOrWhiteSpace` for display text (`Name`, `Category`). Never use `record struct` for string VOs (`default` bypasses validation).

```csharp
public abstract class BaseEntity<TId> where TId : struct
{
    public TId Id { get; protected init; }
    public long Version { get; private set; } = 1;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    protected void SetCreated(DateTimeOffset now) { CreatedAt = now; UpdatedAt = now; Version = 1; }
    protected void SetUpdated(DateTimeOffset now) { UpdatedAt = now; Version++; }
    public void EnsureVersionMatches(long expectedVersion)
    {
        if (Version != expectedVersion)
            throw new ConcurrencyVersionMismatchException(Version, expectedVersion); // 412
    }
}

public abstract class AggregateRoot<TId> : BaseEntity<TId>, IHaveDomainEvents where TId : struct
{
    private readonly List<IDomainEvent> _domainEvents = [];
    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();
    protected void AddDomainEvent(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);
    public void ClearDomainEvents() => _domainEvents.Clear();
}

public readonly record struct TemplateId(Guid Value)
{
    public static TemplateId New() => new(Guid.CreateVersion7());
    public static explicit operator Guid(TemplateId id) => id.Value;
    public static explicit operator TemplateId(Guid value) => new(value);
}

public sealed partial record TemplateSlug
{
    private TemplateSlug(string value) => Value = value;
    public string Value { get; }

    public static TemplateSlug Create(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            throw DomainValidationException.Required(nameof(TemplateSlug));
        var normalized = raw.Trim().ToLowerInvariant();
        if (normalized.Length > 100 || !SlugRegex().IsMatch(normalized))
            throw DomainValidationException.InvalidFormat(nameof(TemplateSlug), normalized);
        return new(normalized);
    }

    [GeneratedRegex(@"^[a-z0-9]+(?:-[a-z0-9]+)*$", RegexOptions.Compiled, matchTimeoutMilliseconds: 100)]
    private static partial Regex SlugRegex();
}

// 4-Step Rich Domain Mutation Verb (all entity setters are private set; private parameterless ctor for EF Core)
public void PublishVersion(int versionNumber, long expectedVersion, DateTimeOffset now)
{
    EnsureVersionMatches(expectedVersion); // STEP 1: Phase 1 concurrency pre-check -> 412
    if (!IsActive)
        throw new BusinessRuleViolationException("Template is inactive.", ErrorCodes.TemplateInactive);
    var target = _versions.SingleOrDefault(v => v.VersionNumber == versionNumber)
        ?? throw NotFoundException.For<TemplateVersion>(versionNumber); // STEP 2: State guards

    foreach (var pub in _versions.Where(v => v.Status == TemplateVersionStatus.Published))
        pub.Archive(now); // STEP 3: Encapsulated mutation (scalar PublishedVersionNumber, zero circular FK)
    target.MarkPublished(now);
    PublishedVersionNumber = versionNumber;
    SetUpdated(now);

    AddDomainEvent(new TemplatePublishedDomainEvent(Id, TenantId, Slug.Value, versionNumber, now)); // STEP 4: Outbox event
}
```

---

## 4. CQRS Command, Query & Pipeline Golden Skeletons (`SmkDoc.Application`)

- **Pipeline Order (Outer -> Inner):** `1. LoggingBehavior` -> `2. TenantGuardBehavior` -> `3. ValidationBehavior` -> `4. IdempotencyBehavior`.
- **Handlers:** `sealed`, `<= 5` DI deps, `<= 35 LOC`, never inject `ISender`. Query Handlers inject `I{Module}ReadModel` only.

```csharp
// 1. Sequential ValidationBehavior (I/O-free FluentValidation; avoids Task.WhenAll allocation & Semgrep error)
public sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        List<ValidationFailure>? failures = null;
        var context = new ValidationContext<TRequest>(request);
        foreach (var validator in validators)
        {
            var result = await validator.ValidateAsync(context, ct);
            if (!result.IsValid)
                (failures ??= []).AddRange(result.Errors);
        }
        if (failures is { Count: > 0 })
            throw ValidationException.FromFluentFailures(failures); // 422 JSON Pointer errors
        return await next();
    }
}

// 2. Create Command Handler — Spool-Before-Commit + Compensating MinIO Orphan Delete
public sealed record CreateTemplateCommand(string Name, string Slug, Stream ContentStream, string FileName)
    : IRequest<TemplateDto>;

public sealed class CreateTemplateCommandHandler(
    ITenantContext tenantContext,
    ITemplateRepository templateRepository,
    IStoragePort storagePort,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<CreateTemplateCommand, TemplateDto>
{
    public async Task<TemplateDto> Handle(CreateTemplateCommand command, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var slug = TemplateSlug.Create(command.Slug);
        if (await templateRepository.ExistsBySlugAsync(tenantId, slug, ct))
            throw ConflictException.DuplicateSlug(slug.Value);

        var now = timeProvider.GetUtcNow();
        var template = Template.Create(tenantId, command.Name, slug, now);
        var ext = Path.GetExtension(command.FileName).ToLowerInvariant();
        var storageKey = $"tenants/{tenantId.Value:D}/templates/{template.Id.Value:D}/v1/template{ext}";

        await storagePort.UploadAsync(StorageBuckets.Templates, storageKey, command.ContentStream, ct);
        try
        {
            template.AddInitialDraftVersion(storageKey, TemplateFormat.FromFileName(command.FileName), now);
            templateRepository.Add(template);
            await unitOfWork.CommitAsync(ct);
            return template.ToDto();
        }
        catch
        {
            await TryDeleteOrphanAsync(storagePort, storageKey); // Best-effort cleanup with CancellationToken.None
            throw;
        }
    }
}

// 3. Idempotent Command — ReadOnlyMemory<byte> (zero IDisposable JsonDocument leak)
public sealed record GenerateDocumentCommand(
    string TemplateSlug,
    string DocumentRef,
    OutputFormat OutputFormat,
    ReadOnlyMemory<byte> VariablesUtf8,
    string IdempotencyKey,
    string PayloadFingerprint) : IRequest<GenerateDocumentDto>, IIdempotentCommand;

// 4. Query Handler — ReadModel Projection ONLY (zero Write Repository)
public sealed record GetTemplateByIdQuery(Guid TemplateId) : IRequest<TemplateDto>;

public sealed class GetTemplateByIdQueryHandler(ITemplateReadModel readModel)
    : IRequestHandler<GetTemplateByIdQuery, TemplateDto>
{
    public async Task<TemplateDto> Handle(GetTemplateByIdQuery query, CancellationToken ct) =>
        await readModel.FindByIdAsync(new TemplateId(query.TemplateId), ct)
            ?? throw NotFoundException.For<Template>(query.TemplateId);
}
```

---

## 5. Thin 3-Step Controller & All 5 Return Archetypes (`SmkDoc.Api`)

Controllers are `sealed`, declare `[Authorize(Policy = ...)]`, inject **`ISender` only**, keep actions `<= 5` LOC, and rely on `ETagResponseFilter` (`IVersionedDto`) for `ETag: "v{version}"` (never set `Response.Headers.ETag` manually).

```csharp
[ApiController, Route("api/v1/templates"), Authorize(Policy = AuthorizationPolicies.CanManageTemplates)]
public sealed class TemplatesController(ISender sender) : ControllerBase
{
    [HttpPost, ProducesResponseType<ApiResponse<TemplateDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromForm] CreateTemplateRequest req, CancellationToken ct)
    {
        await using var stream = req.File.OpenReadStream();
        var result = await sender.Send(new CreateTemplateCommand(req.Name, req.Slug, stream, req.File.FileName), ct);
        return CreatedAtAction(nameof(GetById), new { id = result.Id }, new ApiResponse<TemplateDto>(result)); // 201 + ETag
    }

    [HttpPost("{id:guid}:publish"), ProducesResponseType<ApiResponse<TemplateDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Publish(
        [FromRoute] Guid id, [FromIfMatch] long expectedVersion,
        [FromBody] PublishTemplateRequest req, CancellationToken ct)
    {
        var result = await sender.Send(new PublishTemplateVersionCommand(id, req.VersionNumber, expectedVersion), ct);
        return Ok(new ApiResponse<TemplateDto>(result)); // 200 + ETag via ETagResponseFilter
    }

    [HttpGet, ProducesResponseType<PagedApiResponse<TemplateSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] ListTemplatesQuery query, CancellationToken ct) =>
        Ok(PagedApiResponse<TemplateSummaryDto>.From(await sender.Send(query, ct))); // 200 Paged

    [HttpDelete("{id:guid}"), ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete([FromRoute] Guid id, CancellationToken ct)
    {
        await sender.Send(new DeleteTemplateCommand(id), ct);
        return NoContent(); // 204 Empty (No If-Match required)
    }
    // Async Job 202: Response.Headers.RetryAfter = "2"; return AcceptedAtAction(nameof(GetById), new { id = job.Id }, new ApiResponse<DocumentJobStatusDto>(job));
    // Binary Stream 200: return File(stream, contentType, fileName); (DO NOT await using stream in Controller)
}
```

---

## 6. C# 14 Idioms, Stereotype Suffixes & Ceilings

- **C# 14 & Async:** Primary Constructors for DI; C# 14 `field` keyword; `extension(T)` in `{Aggregate}Mappings.cs`; collection expressions `[]`; `SearchValues<char>` for char-set checks; `.CountBy()` / `.AggregateBy()`; `System.Threading.Lock`; exhaustive `switch` with `_ => throw new UnreachableException()`; `decimal` for money; `StringComparison.Ordinal`; **required `CancellationToken ct` (NO `= default`)** on internal Ports/Repositories/Handlers; no `.ConfigureAwait(false)`.
- **`ValueTask<T>` Discipline:** Use `Task<T>` by default on Application Ports/Handlers; reserve `ValueTask<T>` strictly for high-frequency synchronous-completion paths (L1 cache, `IExceptionHandler.TryHandleAsync`, `SaveChangesInterceptor`) and never `await` twice (`CA2012`).
- **`"new"` is Glue:** Never `new` collaborators/services in methods; construct Entities/VOs via `Create(...)`; `new` is permitted only for Data Records, Exceptions, and `await using` local spools.
- **Two-Tier Validation & Exceptions:** Tier 1 `FluentValidation` (100% I/O-free -> `422`); Tier 2 Domain invariants (`422`/`409`/`412`). Ban `Result<T>` monads (diagnostic DTOs like `ConnectivityCheckDto(bool IsReachable, int LatencyMs, string? FailureCode)` allowed strictly on `200 OK` `:test` endpoints).
- **Locked Suffixes:** `I{Agg}Repository`, `I{Mod}ReadModel`, `I{Concept}Reader`, `I{Concept}Engine`/`Synthesizer`, `{Verb}{Noun}Command`/`Handler`/`Validator`, `Get*ByIdQuery`/`List*Query`, `{Noun}Dto`, `{Agg}Mappings`, `{Verb}{Noun}Request`, `{Noun}{PastVerb}DomainEvent`, `{Subsystem}Options`. **Banned:** `*Service`, `*Manager`, `*Helper`, `*Util*`, `*Queries`, `*Wrapper`, `IRepository<T>`, `ISpecification<T>`, production `*Builder`.
- **Ceilings:** Handler `<= 35 LOC`, Method `<= 40 LOC`, Nesting `<= 2`, Complexity `<= 15`, Params `<= 4`, DI Deps `<= 5`, File `<= 300 LOC` (`1 Public Type = 1 File`).
