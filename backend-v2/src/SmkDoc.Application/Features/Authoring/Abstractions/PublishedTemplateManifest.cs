namespace SmkDoc.Application.Features.Authoring.Abstractions;

public sealed record PublishedTemplateManifest
{
    public required Guid TemplateId { get; init; }

    public required Guid TenantId { get; init; }

    public required string Slug { get; init; }

    public required int VersionNumber { get; init; }

    public required string Format { get; init; }

    public required string StorageKey { get; init; }

    public required string Sha256Hex { get; init; }

    public required string VariableSchemaJson { get; init; }

    public required RenderProfileDto RenderProfile { get; init; }

    public required IReadOnlyList<DatasetBindingDto> DatasetBindings { get; init; }

    public required bool IsActive { get; init; }
}
