using SmkDoc.Domain.Common;

namespace SmkDoc.Domain.Tenancy.Events;

public sealed record TenantActivatedDomainEvent(
    Guid EventId,
    TenantId TenantId,
    DateTimeOffset OccurredAt) : IDomainEvent;
