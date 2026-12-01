using SmkDoc.Domain.Common;

namespace SmkDoc.Application.Common.Exceptions;

public sealed class PreconditionRequiredException(string message)
    : AppException(message, ErrorCodes.PreconditionRequired)
{
    public static PreconditionRequiredException MissingIfMatch() =>
        new("An If-Match header with the expected resource version (e.g. \"v1\") is required for this operation.");
}
