using SmkDoc.Domain.Common;

namespace SmkDoc.Application.Common.Exceptions;

public sealed class SecurityViolationException(string internalMessage, Exception? innerException = null)
    : AppException(internalMessage, ErrorCodes.EgressDenied, innerException)
{
    public static SecurityViolationException EgressDenied(string internalDetail) =>
        new(internalDetail);
}
