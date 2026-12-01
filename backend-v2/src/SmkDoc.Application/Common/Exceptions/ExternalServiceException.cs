using SmkDoc.Domain.Common;

namespace SmkDoc.Application.Common.Exceptions;

public sealed class ExternalServiceException(string message, Exception? innerException = null)
    : AppException(message, ErrorCodes.ExternalServiceUnavailable, innerException)
{
    public static ExternalServiceException Unavailable(string serviceName, Exception? innerException = null) =>
        new($"Upstream dependency '{serviceName}' is unavailable.", innerException);
}
