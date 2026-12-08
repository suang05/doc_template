using SmkDoc.Domain.Authoring.Events;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Domain.Authoring;

public sealed class Template : AggregateRoot<TemplateId>, IMustHaveTenant
{
    private readonly List<TemplateVersion> _versions = [];

    private Template()
    {
    }

    public TenantId TenantId { get; private init; }

    public TemplateSlug Slug { get; private init; } = null!;

    public string Name { get; private set; } = string.Empty;

    public string? Category { get; private set; }

    public int? PublishedVersionNumber { get; private set; }

    public bool IsActive { get; private set; }

    public IReadOnlyCollection<TemplateVersion> Versions => _versions.AsReadOnly();

    public static Template Create(TemplateCreationInput input, DateTimeOffset now) =>
        CreateWithId(TemplateId.New(), input, now);

    public static Template CreateWithId(TemplateId id, TemplateCreationInput input, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(input);
        Guard.NotEmpty(id.Value);

        var template = new Template
        {
            Id = id,
            TenantId = input.TenantId,
            Slug = input.Slug,
            Name = Guard.NotNullOrWhiteSpace(input.Name, 200),
            Category = Guard.OptionalMaxLength(input.Category, 100),
            PublishedVersionNumber = null,
            IsActive = true,
        };
        template.InitializeRoot(now);

        var v1 = TemplateVersion.CreateDraft(input.TenantId, id, 1, input.InitialVersion, now);
        template._versions.Add(v1);
        return template;
    }

    public TemplateVersion AddDraftVersion(TemplateVersionCreationInput input, long expectedVersion, DateTimeOffset now)
    {
        EnsureVersionMatches(expectedVersion);
        return AddDraftVersion(input, now);
    }

    public TemplateVersion AddDraftVersion(TemplateVersionCreationInput input, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(input);
        EnsureActive();

        var nextVersion = _versions.Count == 0 ? 1 : _versions.Max(v => v.VersionNumber) + 1;
        var draft = TemplateVersion.CreateDraft(TenantId, Id, nextVersion, input, now);
        _versions.Add(draft);
        SetUpdated(now);
        return draft;
    }

    public void Update(TemplateUpdateInput input, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(input);
        EnsureVersionMatches(input.ExpectedVersion);

        Name = Guard.NotNullOrWhiteSpace(input.Name, 200);
        Category = Guard.OptionalMaxLength(input.Category, 100);

        var hasDraftChanges = input.VariableSchemaJson is not null
            || input.RenderProfile is not null
            || input.DatasetBindings is not null;

        if (hasDraftChanges)
        {
            var targetDraft = ResolveTargetDraft(input.DraftVersionNumber);
            targetDraft.UpdateDraft(input.VariableSchemaJson, input.RenderProfile, input.DatasetBindings);
        }

        SetUpdated(now);
    }

    public TemplateVersion PublishVersion(int versionNumber, long expectedVersion, DateTimeOffset now)
    {
        EnsureVersionMatches(expectedVersion);
        EnsureActive();

        var target = _versions.SingleOrDefault(v => v.VersionNumber == versionNumber)
            ?? throw NotFoundException.For<TemplateVersion>(versionNumber);

        if (target.Status != TemplateVersionStatus.Draft)
        {
            throw new BusinessRuleViolationException(
                $"Only Draft versions can be published (v{versionNumber} is '{target.Status}').",
                ErrorCodes.ResourceConflict);
        }

        ArchiveCurrentlyPublished();
        target.MarkPublished(now);
        PublishedVersionNumber = target.VersionNumber;
        SetUpdated(now);

        AddDomainEvent(new TemplatePublishedDomainEvent
        {
            EventId = Guid.CreateVersion7(),
            TemplateId = Id,
            TenantId = TenantId,
            Slug = Slug.Value,
            VersionNumber = target.VersionNumber,
            OccurredAt = now,
        });

        return target;
    }

    public TemplateVersion RollbackToVersion(int targetVersionNumber, long expectedVersion, DateTimeOffset now)
    {
        EnsureVersionMatches(expectedVersion);
        EnsureActive();

        var target = _versions.SingleOrDefault(v => v.VersionNumber == targetVersionNumber)
            ?? throw NotFoundException.For<TemplateVersion>(targetVersionNumber);

        if (target.Status != TemplateVersionStatus.Archived)
        {
            throw new BusinessRuleViolationException(
                $"Rollback requires an Archived version (v{targetVersionNumber} is '{target.Status}').",
                ErrorCodes.ResourceConflict);
        }

        ArchiveCurrentlyPublished();
        target.MarkPublished(now);
        PublishedVersionNumber = target.VersionNumber;
        SetUpdated(now);

        AddDomainEvent(new TemplatePublishedDomainEvent
        {
            EventId = Guid.CreateVersion7(),
            TemplateId = Id,
            TenantId = TenantId,
            Slug = Slug.Value,
            VersionNumber = target.VersionNumber,
            OccurredAt = now,
        });

        return target;
    }

    public void Deactivate(DateTimeOffset now)
    {
        if (!IsActive)
        {
            throw new BusinessRuleViolationException("Template is already inactive.", ErrorCodes.TemplateInactive);
        }

        ArchiveCurrentlyPublished();
        PublishedVersionNumber = null;
        IsActive = false;
        SetUpdated(now);

        AddDomainEvent(new TemplateDeactivatedDomainEvent
        {
            EventId = Guid.CreateVersion7(),
            TemplateId = Id,
            TenantId = TenantId,
            Slug = Slug.Value,
            OccurredAt = now,
        });
    }

    private void ArchiveCurrentlyPublished()
    {
        foreach (var published in _versions.Where(v => v.Status == TemplateVersionStatus.Published))
        {
            published.MarkArchived();
        }
    }

    private TemplateVersion ResolveTargetDraft(int? requestedVersionNumber)
    {
        if (requestedVersionNumber is { } ver)
        {
            return _versions.SingleOrDefault(v => v.VersionNumber == ver)
                ?? throw NotFoundException.For<TemplateVersion>(ver);
        }

        return _versions
            .Where(v => v.Status == TemplateVersionStatus.Draft)
            .OrderByDescending(v => v.VersionNumber)
            .FirstOrDefault()
            ?? throw new BusinessRuleViolationException(
                "No mutable Draft version exists on this template. Upload a new Draft version first.",
                ErrorCodes.ResourceConflict);
    }

    private void EnsureActive()
    {
        if (!IsActive)
        {
            throw new BusinessRuleViolationException("Template is deactivated.", ErrorCodes.TemplateInactive);
        }
    }
}
