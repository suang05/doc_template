using SmkDoc.Domain.Common;

namespace SmkDoc.Application.Common.Exceptions;

public sealed class ExternalServiceException(
    string message,
    Exception? innerException = null,
    string errorCode = ErrorCodes.ExternalServiceUnavailable)
    : AppException(message, errorCode, innerException)
{
    public static ExternalServiceException Unavailable(string serviceName, Exception? innerException = null) =>
        new($"Upstream dependency '{serviceName}' is unavailable.", innerException);
}
