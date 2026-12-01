using SmkDoc.Domain.Common;

namespace SmkDoc.Application.Common.Exceptions;

public sealed class TenantContextNotResolvedException(string message)
    : AppException(message, ErrorCodes.InternalError)
{
    public static TenantContextNotResolvedException MissingDataPlaneTenant() =>
        new("Tenant context has not been resolved for a tenant-scoped operation.");

    public static TenantContextNotResolvedException MissingControlPlaneScope() =>
        new("Control-plane scope has not been resolved for a management operation.");
}
