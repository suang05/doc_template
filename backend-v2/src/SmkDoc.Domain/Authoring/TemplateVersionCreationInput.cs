using SmkDoc.Domain.Common;

namespace SmkDoc.Domain.Authoring;

public sealed record TemplateVersionCreationInput
{
    public Guid? VersionId { get; init; }

    public required TemplateFormat Format { get; init; }

    public required string StorageKey { get; init; }

    public required Sha256Hash Sha256 { get; init; }

    public required string VariableSchemaJson { get; init; }

    public RenderProfile? RenderProfile { get; init; }

    public IReadOnlyList<DatasetBinding>? DatasetBindings { get; init; }
}
