namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed record DocumentDownloadTarget
{
    public required Guid DocumentId { get; init; }

    public required string DocumentRef { get; init; }

    public required int VersionNumber { get; init; }

    public required string OutputFormat { get; init; }

    public required string StorageKey { get; init; }

    public required long FileSizeBytes { get; init; }

    public required string Sha256Hex { get; init; }
}
