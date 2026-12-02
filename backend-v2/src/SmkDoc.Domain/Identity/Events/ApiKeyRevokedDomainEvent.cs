using SmkDoc.Domain.Common;

namespace SmkDoc.Domain.Identity.Events;

public sealed record ApiKeyRevokedDomainEvent(
    Guid EventId,
    ApiKeyId ApiKeyId,
    TenantId TenantId,
    string KeyPrefix,
    DateTimeOffset OccurredAt) : IDomainEvent;
