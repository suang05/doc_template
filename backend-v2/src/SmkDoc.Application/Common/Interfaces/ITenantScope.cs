using SmkDoc.Domain.Common;

namespace SmkDoc.Application.Common.Interfaces;

public interface ITenantScope
{
    IDisposable BeginTenantScope(TenantId tenantId, string callerIdentity, ActorType actorType, Guid? actorId = null);

    IDisposable BeginControlPlaneScope(string callerIdentity, ActorType actorType, Guid? actorId = null);
}
