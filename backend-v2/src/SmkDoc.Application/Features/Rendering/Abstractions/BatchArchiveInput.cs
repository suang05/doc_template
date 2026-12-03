namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed record BatchArchiveInput
{
    public required Guid TenantId { get; init; }

    public required Guid JobId { get; init; }

    public required string FinalStatus { get; init; }

    public required int TotalCount { get; init; }

    public required bool BundleAsZip { get; init; }

    public required DateTimeOffset CompletedAt { get; init; }

    public required IReadOnlyList<BatchArchiveEntrySpec> SucceededEntries { get; init; }

    public required IReadOnlyList<BatchManifestFailedItem> FailedItems { get; init; }
}
