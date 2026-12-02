namespace SmkDoc.Application.Common.Interfaces;

public interface IRequestTenantBinder
{
    IDisposable BeginUserTenantScope(Guid tenantId, string callerIdentity, Guid userId);

    IDisposable BeginSuperAdminTenantScope(Guid tenantId, string callerIdentity, Guid userId);

    IDisposable BeginApiKeyTenantScope(Guid tenantId, string callerIdentity, Guid apiKeyId);

    IDisposable BeginSuperAdminControlPlaneScope(string callerIdentity, Guid userId);
}
