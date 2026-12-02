using SmkDoc.Domain.Common;

namespace SmkDoc.Application.Common.Exceptions;

public sealed class BadRequestException(string message, string errorCode = ErrorCodes.MalformedRequest)
    : AppException(message, errorCode)
{
    public static BadRequestException TenantContextRequired() =>
        new("The Tenant-Id header with a valid UUID is required for Data-Plane requests.", ErrorCodes.TenantContextRequired);

    public static BadRequestException TenantContextMismatch() =>
        new("The Tenant-Id header does not match the authenticated API key tenant.", ErrorCodes.TenantContextMismatch);
}
