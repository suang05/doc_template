using SmkDoc.Domain.Common;

namespace SmkDoc.Domain.Integration.Events;

public sealed record DatasetUpdatedDomainEvent : IDomainEvent
{
    public required Guid EventId { get; init; }

    public required DatasetId DatasetId { get; init; }

    public required TenantId TenantId { get; init; }

    public required string Alias { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }
}
