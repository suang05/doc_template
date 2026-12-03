using System.Diagnostics.CodeAnalysis;

namespace SmkDoc.Application.Features.Authoring.Abstractions;

[ExcludeFromCodeCoverage]
public sealed record StagedTemplateDto
{
    public required Guid StagedId { get; init; }

    public required string FileName { get; init; }

    public required string Format { get; init; }

    public required long FileSizeBytes { get; init; }

    public required string Sha256Hex { get; init; }

    public required IReadOnlyList<string> DiscoveredVariables { get; init; }

    public required string SuggestedVariableSchema { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }
}

[ExcludeFromCodeCoverage]
public sealed record StagedTemplateRecord
{
    public required Guid StagedId { get; init; }

    public required Guid TenantId { get; init; }

    public required string FileName { get; init; }

    public required string Format { get; init; }

    public required string FileExtension { get; init; }

    public required string ContentType { get; init; }

    public required string TempStorageKey { get; init; }

    public required long FileSizeBytes { get; init; }

    public required string Sha256Hex { get; init; }

    public required IReadOnlyList<string> DiscoveredVariables { get; init; }

    public required string SuggestedVariableSchema { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }
}
