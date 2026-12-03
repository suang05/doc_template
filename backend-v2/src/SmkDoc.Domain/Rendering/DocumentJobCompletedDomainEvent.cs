using SmkDoc.Domain.Common;

namespace SmkDoc.Domain.Rendering;

public sealed record DocumentJobCompletedDomainEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.CreateVersion7();

    public required Guid JobId { get; init; }

    public required Guid TenantId { get; init; }

    public required string Status { get; init; }

    public required int TotalCount { get; init; }

    public required int SucceededCount { get; init; }

    public required int FailedCount { get; init; }

    public string? ArchiveStorageKey { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }
}
