using SmkDoc.Domain.Common;

namespace SmkDoc.Domain.Tenancy.Events;

public sealed record TenantSuspendedDomainEvent(
    Guid EventId,
    TenantId TenantId,
    DateTimeOffset OccurredAt) : IDomainEvent;
