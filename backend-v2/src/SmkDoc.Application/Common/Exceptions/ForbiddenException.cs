using SmkDoc.Domain.Common;

namespace SmkDoc.Application.Common.Exceptions;

public sealed class ForbiddenException(string message, string errorCode = ErrorCodes.Forbidden)
    : AppException(message, errorCode)
{
    public static ForbiddenException InsufficientScope() =>
        new("The API key does not have sufficient scope for this operation.", ErrorCodes.InsufficientKeyScope);

    public static ForbiddenException TenantSuspended() =>
        new("This tenant is currently suspended.", ErrorCodes.TenantSuspended);

    public static ForbiddenException Denied(string reason) =>
        new(reason, ErrorCodes.Forbidden);
}
