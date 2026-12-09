using SmkDoc.Domain.Common;

namespace SmkDoc.Application.Common.Exceptions;

/// <summary>
/// Canonical HTTP/boundary wire error codes consumed by <c>SmkDoc.Api</c>,
/// keeping Api decoupled from <c>SmkDoc.Domain</c> while eliminating duplicate error literals.
/// </summary>
public static class PlatformErrorCodes
{
    // HTTP Transport-Only Wire Codes
    public const string MethodNotAllowed = "METHOD_NOT_ALLOWED";
    public const string UnsupportedMediaType = "UNSUPPORTED_MEDIA_TYPE";
    public const string RateLimitExceeded = "RATE_LIMIT_EXCEEDED";

    // Re-exported Boundary Codes Consumed by SmkDoc.Api
    public const string MalformedRequest = ErrorCodes.MalformedRequest;
    public const string Unauthorized = ErrorCodes.Unauthorized;
    public const string Forbidden = ErrorCodes.Forbidden;
    public const string NotFound = ErrorCodes.NotFound;
    public const string PayloadTooLarge = ErrorCodes.PayloadTooLarge;
    public const string ValidationFailed = ErrorCodes.ValidationFailed;
    public const string InternalError = ErrorCodes.InternalError;
    public const string GatewayTimeout = ErrorCodes.GatewayTimeout;
}
