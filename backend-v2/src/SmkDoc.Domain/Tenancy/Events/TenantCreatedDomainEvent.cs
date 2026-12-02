using SmkDoc.Domain.Common;

namespace SmkDoc.Domain.Tenancy.Events;

public sealed record TenantCreatedDomainEvent(
    Guid EventId,
    TenantId TenantId,
    string Slug,
    DateTimeOffset OccurredAt) : IDomainEvent;
