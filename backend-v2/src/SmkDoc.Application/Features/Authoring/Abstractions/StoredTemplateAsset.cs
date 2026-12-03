using SmkDoc.Domain.Authoring;

namespace SmkDoc.Application.Features.Authoring.Abstractions;

public sealed record StoredTemplateAsset
{
    public required TemplateFormat Format { get; init; }

    public required string FileExtension { get; init; }

    public required string ContentType { get; init; }

    public required string StorageKey { get; init; }

    public required long FileSizeBytes { get; init; }

    public required string Sha256Hex { get; init; }

    public required IReadOnlyList<string> DiscoveredVariables { get; init; }

    public required string SuggestedVariableSchemaJson { get; init; }

    public required DateTimeOffset UploadedAt { get; init; }
}
