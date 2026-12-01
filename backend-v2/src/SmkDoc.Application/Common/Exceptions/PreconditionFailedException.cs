using SmkDoc.Domain.Common;

namespace SmkDoc.Application.Common.Exceptions;

public sealed class PreconditionFailedException(string message, Exception? innerException = null)
    : AppException(message, ErrorCodes.PreconditionFailed, innerException)
{
    public static PreconditionFailedException VersionMismatch(Exception? innerException = null) =>
        new("The resource was modified by another request. Reload the latest version and retry.", innerException);

    public static PreconditionFailedException InvalidIfMatchHeader() =>
        new("The If-Match header must be a strong quoted version tag in the format \"v{number}\".");
}
