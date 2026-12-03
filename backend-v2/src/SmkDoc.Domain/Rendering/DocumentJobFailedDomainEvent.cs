using SmkDoc.Domain.Common;

namespace SmkDoc.Domain.Rendering;

public sealed record DocumentJobFailedDomainEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.CreateVersion7();

    public required Guid JobId { get; init; }

    public required Guid TenantId { get; init; }

    public required int TotalCount { get; init; }

    public required int FailedCount { get; init; }

    public required string ErrorCode { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }
}
