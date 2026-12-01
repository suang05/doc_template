using SmkDoc.Domain.Common;

namespace SmkDoc.Application.Common.Interfaces;

public interface ITenantContext
{
    bool IsControlPlane { get; }

    string CallerIdentity { get; }

    ActorType ActorType { get; }

    Guid? ActorId { get; }

    TenantId GetRequiredTenantId();

    TenantId? TryGetTenantId();
}
