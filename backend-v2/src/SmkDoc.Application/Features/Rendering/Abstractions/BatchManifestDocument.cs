namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed record BatchManifestDocument
{
    public required Guid JobId { get; init; }

    public required Guid TenantId { get; init; }

    public required string Status { get; init; }

    public required int TotalCount { get; init; }

    public required int SucceededCount { get; init; }

    public required int FailedCount { get; init; }

    public required DateTimeOffset CompletedAt { get; init; }

    public required IReadOnlyList<BatchManifestSucceededItem> SucceededItems { get; init; }

    public required IReadOnlyList<BatchManifestFailedItem> FailedItems { get; init; }
}
