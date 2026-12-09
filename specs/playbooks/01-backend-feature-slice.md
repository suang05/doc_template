# Playbook 01 — Backend Vertical Feature Slice (Domain -> Application -> Api)

<scope>
DocumentId: playbook-01-backend-feature-slice
Role: Authoritative execution guide for building any backend feature slice (Domain Entity/Aggregate/VO, CQRS Command/Query Handler, FluentValidation Validator, and Thin API Controller).
CompanionContracts: `../contracts/domain-model-and-schema.md`, `../contracts/api-wire-and-errors.md`
</scope>

---

## 1. Solution Topology, 5 Symmetric Modules & 3-Zone Interface Placement

Organize all layers symmetrically into 5 Bounded Contexts: `Tenancy`, `Identity`, `Authoring`, `Integration`, `Rendering`. Prohibit vague catch-all folders (`Helpers/`, `Utils/`, `Managers/`, `Services/`, `Wrappers/`).

```text
backend-v2/src/
├── SmkDoc.Domain/{Common | Tenancy | Identity | Authoring | Integration | Rendering}/
├── SmkDoc.Application/
│   ├── Common/{Behaviors | Exceptions | Interfaces | Models}/       # PlatformErrorCodes, PagedResult<T>, CursorPagedResult<T>
│   └── Features/{Module}/{Abstractions | {SliceName}}/              # Command/Query + Validator + Handler + Dto
├── SmkDoc.Infrastructure/{Persistence | Messaging | Notifications | Caching | Storage | Rendering | ExternalData | Security}/
├── SmkDoc.Api/{Controllers/{Module} | Contracts/{Module} | Middleware | Filters | Binders | Extensions}/
├── SmkDoc.Worker/{Workers | Program.cs}
└── SmkDoc.Migrator/{Program.cs}                                     # Isolated EF Core migration & --seed-admin CLI host (smk_migrator)
```

| Interface Zone | Exact Physical Path | Permitted Scope |
|---|---|---|
| **Zone 1: Write Repositories** | `SmkDoc.Domain/{Module}/I{Aggregate}Repository.cs` | Aggregate Root writes consumed strictly by owning-module Command Handlers. |
| **Zone 2: Module Contracts** | `SmkDoc.Application/Features/{Module}/Abstractions/` | `I{Module}ReadModel`, cohesive Engines (`ITemplateAssetIngestor`, `IDataBindingEngine`, `IDocumentSynthesizer`), narrow cross-module readers (`ITenantQuotaReader`, `ITenantStatusReader`, `IPublishedTemplateReader`, `IDatasetExecutionPort`). |
| **Zone 3: Platform Ports** | `SmkDoc.Application/Common/Interfaces/` | Technology-agnostic infra ports ONLY: `ITenantContext`, `ITenantScope`, `IUnitOfWork`, `IIdempotencyScope`, `IStoragePort`, `IDocumentJobQueue`, `IEventBus`, `IWebhookDispatcher`. |

---

## 2. Layer Dependency Law & API Boundary Purity

- **Strict Inward Direction:** `Api` / `Worker` / `Migrator` -> `Infrastructure` (DI Composition Root `Program.cs` / `Extensions/` only) -> `Application` -> `Domain` (pure BCL only; zero NuGet/ORM/MediatR refs).
- **Zero `Api -> Domain` Coupling & Strict `*Request` Boundary:** Controllers MUST bind HTTP inputs (`[FromBody]`, `[FromForm]`, `[FromQuery]`) exclusively into `*Request` contracts in `SmkDoc.Api/Contracts/{Module}/` — **never** bind Application Commands/Queries directly on Controller actions. Pass primitive `Guid` values into Commands/Queries (Handlers construct Strongly-Typed IDs in Step 1). Unwrap `IFormFile` into `(Stream, FileName)` in Controllers. Never return Domain Entities from Handlers.
- **Cross-Module Isolation:** Module A never injects Module B's Write Repository; read synchronously via Module B's `Abstractions/` port or react asynchronously via Outbox `IDomainEvent`.

---

## 3. Domain 3-Tier Entity Hierarchy & Golden Skeletons (`SmkDoc.Domain`)

- **3-Tier Base Hierarchy (1:1 with `contracts/domain-model-and-schema.md §2`):**
  1. `Entity<TId>`: `Id`, `CreatedAt` ONLY (for immutable/append-only `TemplateVersion`, `DocumentVersion`, `GenerationLog`, `AuditLog`, and child `DocumentJobItem`).
  2. `AggregateRoot<TId> : Entity<TId>, IHaveDomainEvents, IConcurrencyAware`: adds `long Version = 1`, `UpdatedAt`, `SetUpdated(now)`, `EnsureVersionMatches(expectedVersion)`, and `DomainEvents` (for all 9 mutable Aggregate Roots).
  3. Join entity (`TenantMember`): composite key `(TenantId, UserId)` owned by `User` (does not inherit `Entity<TId>`).
- **Value Object vs. Primitive:** Create `sealed partial record` VOs ONLY for formatted/normalized/composite scalars (`TemplateSlug`, `FontSlug`, `EmailAddress`, `DatasetAlias`, `Sha256Hash`, `TenantQuota`). Use plain `string` + `Guard.NotNullOrWhiteSpace` for display text (`Name`, `Category`). Never use `record struct` for string VOs (`default` bypasses validation).

```csharp
public abstract class Entity<TId> where TId : struct
{
    public TId Id { get; protected init; }
    public DateTimeOffset CreatedAt { get; private set; }
    protected void SetCreated(DateTimeOffset now) => CreatedAt = now;
}

public abstract class AggregateRoot<TId> : Entity<TId>, IHaveDomainEvents, IConcurrencyAware where TId : struct
{
    private readonly List<IDomainEvent> _domainEvents = [];
    public long Version { get; private set; } = 1;
    public DateTimeOffset UpdatedAt { get; private set; }
    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    protected void InitializeRoot(DateTimeOffset now) { SetCreated(now); UpdatedAt = now; Version = 1; }
    protected void SetUpdated(DateTimeOffset now) { UpdatedAt = now; Version++; }
    public void EnsureVersionMatches(long expectedVersion)
    {
        if (Version != expectedVersion)
            throw new ConcurrencyVersionMismatchException(Version, expectedVersion); // 412
    }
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
        if (string.IsNullOrWhiteSpace(raw)) throw DomainValidationException.Required(nameof(TemplateSlug));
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
    if (!IsActive) throw new BusinessRuleViolationException("Template is inactive.", ErrorCodes.TemplateInactive);
    var target = _versions.SingleOrDefault(v => v.VersionNumber == versionNumber)
        ?? throw NotFoundException.For<TemplateVersion>(versionNumber); // STEP 2: State guards

    foreach (var pub in _versions.Where(v => v.Status == TemplateVersionStatus.Published))
        pub.Archive(now); // STEP 3: Encapsulated mutation (scalar PublishedVersionNumber, zero circular FK)
    target.MarkPublished(now);
    PublishedVersionNumber = versionNumber;
    SetUpdated(now);
    AddDomainEvent(new TemplatePublishedDomainEvent(Id, TenantId, Slug.Value, versionNumber, now)); // STEP 4: Outbox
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
            if (!result.IsValid) (failures ??= []).AddRange(result.Errors);
        }
        if (failures is { Count: > 0 }) throw ValidationException.FromFluentFailures(failures); // 422
        return await next();
    }
}

// 2. Create Command Handler — Validate Format -> Quota Check -> Scan & Hash -> Upload -> Commit + Compensate
public sealed record CreateTemplateCommand : IRequest<TemplateDto>
{
    public required string Name { get; init; }
    public required string Slug { get; init; }
    public string? Category { get; init; }
    public required Stream ContentStream { get; init; }
    public required string FileName { get; init; }
}

public sealed class CreateTemplateCommandHandler(
    ITenantContext tenantContext,
    ITemplateRepository templateRepository,
    ITenantQuotaReader quotaReader,
    ITemplateAssetIngestor assetIngestor, // HybridSpool -> ZipBomb/XXE Scan -> SHA-256 -> MinIO Upload
    IUnitOfWork unitOfWork) : IRequestHandler<CreateTemplateCommand, TemplateDto>
{
    public async Task<TemplateDto> Handle(CreateTemplateCommand command, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var slug = TemplateSlug.Create(command.Slug);
        var format = TemplateFormat.FromFileName(command.FileName); // STEP 1: Fail-fast format check BEFORE I/O
        if (await templateRepository.ExistsBySlugAsync(tenantId, slug, ct))
            throw ConflictException.DuplicateSlug(slug.Value);
        await EnsureTemplateQuotaAsync(tenantId, ct);

        var templateId = TemplateId.New();
        var versionId = Guid.CreateVersion7();
        var asset = await assetIngestor.ScanHashAndUploadAsync(tenantId, templateId, versionId, format, command.ContentStream, ct);
        try
        {
            var now = TimeProvider.System.GetUtcNow();
            var template = Template.CreateWithId(templateId, tenantId, command.Name, slug, command.Category, now);
            template.AddInitialDraftVersion(versionId, asset.StorageKey, asset.Sha256Hex, format, now);
            templateRepository.Add(template);
            await unitOfWork.CommitAsync(ct);
            return template.ToDto();
        }
        catch { await assetIngestor.TryDeleteOrphanAsync(asset.StorageKey, CancellationToken.None); throw; } // Best-effort cleanup
    }
}

// 3. Idempotent Command — required init properties (avoids S107 positional ctor bloat; covers full contract)
public sealed record GenerateDocumentCommand : IRequest<GenerateDocumentDto>, IIdempotentCommand
{
    public required string TemplateSlug { get; init; }
    public required string DocumentRef { get; init; }
    public required OutputFormat OutputFormat { get; init; }
    public required ReadOnlyMemory<byte> VariablesUtf8 { get; init; }
    public required string IdempotencyKey { get; init; }
    public required string PayloadFingerprint { get; init; }
    public bool AllowRevision { get; init; }
    public ReadOnlyMemory<byte>? DatasetParamsUtf8 { get; init; }
    public RenderProfileOverride? RenderProfileOverride { get; init; }
}
```

---

## 5. Thin 3-Step Controller & All 5 Return Archetypes (`SmkDoc.Api`)

Controllers are `sealed`, declare `[Authorize(Policy = ...)]`, inject **`ISender` only**, bind HTTP inputs strictly to `*Request` contracts, keep actions `<= 5` LOC, and rely on `ETagResponseFilter` (`IVersionedDto`) for `ETag: "v{version}"`.

```csharp
[ApiController, Route("api/v1/templates"), Authorize(Policy = AuthorizationPolicies.CanManageTemplates)]
public sealed class TemplatesController(ISender sender) : ControllerBase
{
    [HttpGet("{id:guid}"), ProducesResponseType<ApiResponse<TemplateDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById([FromRoute] Guid id, CancellationToken ct) =>
        Ok(new ApiResponse<TemplateDto>(await sender.Send(new GetTemplateByIdQuery(id), ct)));

    [HttpPost, ProducesResponseType<ApiResponse<TemplateDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromForm] CreateTemplateRequest req, CancellationToken ct)
    {
        await using var stream = req.File.OpenReadStream();
        var cmd = new CreateTemplateCommand { Name = req.Name, Slug = req.Slug, Category = req.Category, ContentStream = stream, FileName = req.File.FileName };
        var result = await sender.Send(cmd, ct);
        return Created(new Uri($"/api/v1/templates/{result.Id:D}", UriKind.Relative), new ApiResponse<TemplateDto>(result)); // 201 + Relative Location + ETag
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
    public async Task<IActionResult> List([FromQuery] ListTemplatesRequest req, CancellationToken ct)
    {
        var query = new ListTemplatesQuery(req.Page, req.PageSize, req.Sort, req.Search); // Api Request -> App Query
        return Ok(PagedApiResponse<TemplateSummaryDto>.From(await sender.Send(query, ct)));
    }
    // 202 Async Job: Response.Headers.RetryAfter = "2"; return Accepted(new Uri($"/api/v1/document-jobs/{job.Id:D}", UriKind.Relative), new ApiResponse<DocumentJobStatusDto>(job));
    // 200 Binary Stream: return File(stream, contentType, fileName); (NEVER await using stream in Controller)
    // 204 Delete: await sender.Send(new DeleteTemplateCommand(id), ct); return NoContent();
}
```

---

## 6. C# 14 Idioms, Stereotype Suffixes & Ceilings

- **C# 14 & Async:** Primary Constructors for DI; C# 14 `field` keyword; `extension(T)` in `{Aggregate}Mappings.cs`; collection expressions `[]`; `SearchValues<char>`; `.CountBy()`/`.AggregateBy()`; `System.Threading.Lock`; exhaustive `switch` with `_ => throw new UnreachableException()`; `decimal` for money; `StringComparison.Ordinal`; **required `CancellationToken ct` (NO `= default`)** on internal Ports/Repositories/Handlers; no `.ConfigureAwait(false)`.
- **`ValueTask<T>` Discipline:** Use `Task<T>` by default; reserve `ValueTask<T>` strictly for high-frequency synchronous-completion paths (L1 cache, `IExceptionHandler.TryHandleAsync`, `SaveChangesInterceptor`/`DbTransactionInterceptor`) and never `await` twice (`CA2012`).
- **`"new"` is Glue:** Never `new` collaborators/services in methods; construct Entities/VOs via `Create(...)`; `new` is permitted only for Data Records, Exceptions, and `await using` local spools.
- **Two-Tier Validation & Exceptions:** Tier 1 `FluentValidation` (100% I/O-free -> `422`); Tier 2 Domain invariants (`422`/`409`/`412`). Ban `Result<T>` monads (diagnostic DTOs like `ConnectivityCheckDto(bool IsReachable, int LatencyMs, string? FailureCode)` allowed strictly on `200 OK` `:test` endpoints).
- **Locked Suffixes:** `I{Agg}Repository`, `I{Mod}ReadModel`, `I{Concept}Reader`, `I{Concept}Engine`/`Synthesizer`/`Ingestor`, `{Verb}{Noun}Command`/`Handler`/`Validator`, `Get*ByIdQuery`/`List*Query`, `{Noun}Dto`, `{Agg}Mappings`, `{Verb}{Noun}Request`, `{Noun}{PastVerb}DomainEvent`, `{Subsystem}Options`. **Banned:** `*Service`, `*Manager`, `*Helper`, `*Util*`, `*Queries`, `*Wrapper`, `IRepository<T>`, `ISpecification<T>`, production `*Builder`.
- **Ceilings:** Handler `<= 35 LOC`, Method `<= 40 LOC`, Nesting `<= 2`, Complexity `<= 15`, Regular Method Params `<= 4`, DI Constructor Params `<= 5` (`S107` threshold `= 5` + ArchTest Rule #8; Data Records with `> 4` fields use `required init` properties), File `<= 300 LOC` (`1 Public Type = 1 File`).
