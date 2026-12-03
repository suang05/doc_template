using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed record GenerateDocumentDto : IVersionedDto
{
    public required Guid Id { get; init; }

    public required string DocumentRef { get; init; }

    public required int VersionNumber { get; init; }

    public required string OutputFormat { get; init; }

    public required long FileSizeBytes { get; init; }

    public required string Sha256Hex { get; init; }

    public required int RenderDurationMs { get; init; }

    public required string DownloadUrl { get; init; }

    public required long Version { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
