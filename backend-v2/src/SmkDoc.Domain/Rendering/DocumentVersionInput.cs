using SmkDoc.Domain.Common;

namespace SmkDoc.Domain.Rendering;

public sealed record DocumentVersionInput
{
    public Guid? VersionId { get; init; }

    public required int TemplateVersionNumber { get; init; }

    public required OutputFormat OutputFormat { get; init; }

    public required string StorageKey { get; init; }

    public required long FileSizeBytes { get; init; }

    public required Sha256Hash Sha256 { get; init; }
}
