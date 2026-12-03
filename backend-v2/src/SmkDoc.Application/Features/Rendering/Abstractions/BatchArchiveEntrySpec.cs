namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed record BatchArchiveEntrySpec
{
    public required int ItemIndex { get; init; }

    public required string DocumentRef { get; init; }

    public required Guid DocumentId { get; init; }

    public required string StorageKey { get; init; }

    public required string ArchiveEntryPath { get; init; }

    public required long FileSizeBytes { get; init; }

    public required string Sha256Hex { get; init; }
}
