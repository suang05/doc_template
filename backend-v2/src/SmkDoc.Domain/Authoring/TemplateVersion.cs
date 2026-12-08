using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Domain.Authoring;

public sealed class TemplateVersion : Entity<Guid>, IMustHaveTenant
{
    private List<DatasetBinding> _datasetBindings = [];

    private TemplateVersion()
    {
    }

    public TenantId TenantId { get; private init; }

    public TemplateId TemplateId { get; private init; }

    public int VersionNumber { get; private init; }

    public TemplateFormat Format { get; private init; }

    public TemplateVersionStatus Status { get; private set; }

    public string StorageKey { get; private init; } = string.Empty;

    public Sha256Hash Sha256Hex { get; private init; } = null!;

    public string VariableSchema { get; private set; } = "{}";

    public RenderProfile RenderProfile { get; private set; } = RenderProfile.Default();

    public IReadOnlyList<DatasetBinding> DatasetBindings => _datasetBindings.AsReadOnly();

    public DateTimeOffset? PublishedAt { get; private set; }

    internal static TemplateVersion CreateDraft(
        TenantId tenantId,
        TemplateId templateId,
        int versionNumber,
        TemplateVersionCreationInput input,
        DateTimeOffset now)
    {
        if (input.Format == TemplateFormat.None)
        {
            throw DomainValidationException.Required(nameof(TemplateFormat));
        }

        Guard.InRange(versionNumber, 1, 100_000);
        var version = new TemplateVersion
        {
            Id = input.VersionId is { } vid && vid != Guid.Empty ? vid : Guid.CreateVersion7(),
            TenantId = tenantId,
            TemplateId = templateId,
            VersionNumber = versionNumber,
            Format = input.Format,
            Status = TemplateVersionStatus.Draft,
            StorageKey = Guard.NotNullOrWhiteSpace(input.StorageKey, 500),
            Sha256Hex = input.Sha256,
            VariableSchema = NormalizeJsonSchema(input.VariableSchemaJson),
            RenderProfile = input.RenderProfile is null
                ? RenderProfile.Default()
                : RenderProfile.Validate(input.RenderProfile),
            _datasetBindings = NormalizeBindings(input.DatasetBindings),
        };
        version.SetCreated(now);

        return version;
    }

    internal void UpdateDraft(
        string? variableSchemaJson,
        RenderProfile? renderProfile,
        IReadOnlyList<DatasetBinding>? datasetBindings)
    {
        if (Status != TemplateVersionStatus.Draft)
        {
            throw new BusinessRuleViolationException(
                "Published or Archived template versions are immutable. Create a new Draft version instead.",
                ErrorCodes.ResourceConflict);
        }

        if (variableSchemaJson is not null)
        {
            VariableSchema = NormalizeJsonSchema(variableSchemaJson);
        }

        if (renderProfile is not null)
        {
            RenderProfile = RenderProfile.Validate(renderProfile);
        }

        if (datasetBindings is not null)
        {
            _datasetBindings = NormalizeBindings(datasetBindings);
        }
    }

    internal void MarkPublished(DateTimeOffset now)
    {
        Status = TemplateVersionStatus.Published;
        PublishedAt = now;
    }

    internal void MarkArchived() => Status = TemplateVersionStatus.Archived;

    private static string NormalizeJsonSchema(string raw) =>
        string.IsNullOrWhiteSpace(raw) ? "{}" : Guard.NotNullOrWhiteSpace(raw, 200_000);

    private static List<DatasetBinding> NormalizeBindings(IReadOnlyList<DatasetBinding>? bindings)
    {
        if (bindings is null || bindings.Count == 0)
        {
            return [];
        }

        var list = new List<DatasetBinding>(bindings.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var binding in bindings)
        {
            var normalized = DatasetBinding.Create(binding.Alias, binding.ParameterMap);
            if (!seen.Add(normalized.Alias))
            {
                throw DomainValidationException.InvalidFormat(nameof(DatasetBindings), $"Duplicate dataset alias '{normalized.Alias}'.");
            }

            list.Add(normalized);
        }

        return list;
    }
}
