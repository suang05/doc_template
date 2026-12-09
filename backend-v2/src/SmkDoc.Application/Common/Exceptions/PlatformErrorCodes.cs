using SmkDoc.Domain.Common;

namespace SmkDoc.Application.Common.Exceptions;

/// <summary>
/// Canonical wire-level error code catalog shared across Application and Api layers,
/// keeping Api decoupled from Domain while eliminating duplicate error literals.
/// </summary>
public static class PlatformErrorCodes
{
    // HTTP Transport & Boundary Wire Codes
    public const string MethodNotAllowed = "METHOD_NOT_ALLOWED";
    public const string UnsupportedMediaType = "UNSUPPORTED_MEDIA_TYPE";
    public const string RateLimitExceeded = "RATE_LIMIT_EXCEEDED";

    // Re-exported Domain & Platform Invariant Codes
    public const string MalformedRequest = ErrorCodes.MalformedRequest;
    public const string TenantContextRequired = ErrorCodes.TenantContextRequired;
    public const string TenantContextMismatch = ErrorCodes.TenantContextMismatch;
    public const string Unauthorized = ErrorCodes.Unauthorized;
    public const string Forbidden = ErrorCodes.Forbidden;
    public const string InsufficientKeyScope = ErrorCodes.InsufficientKeyScope;
    public const string TenantSuspended = ErrorCodes.TenantSuspended;
    public const string EgressDenied = ErrorCodes.EgressDenied;
    public const string NotFound = ErrorCodes.NotFound;
    public const string ResourceConflict = ErrorCodes.ResourceConflict;
    public const string DuplicateSlug = ErrorCodes.DuplicateSlug;
    public const string DuplicateDocumentRef = ErrorCodes.DuplicateDocumentRef;
    public const string IdempotencyInProgress = ErrorCodes.IdempotencyInProgress;
    public const string PreconditionFailed = ErrorCodes.PreconditionFailed;
    public const string PayloadTooLarge = ErrorCodes.PayloadTooLarge;
    public const string ValidationFailed = ErrorCodes.ValidationFailed;
    public const string SchemaValidationFailed = ErrorCodes.SchemaValidationFailed;
    public const string UnsupportedFormat = ErrorCodes.UnsupportedFormat;
    public const string IdempotencyKeyReused = ErrorCodes.IdempotencyKeyReused;
    public const string PreconditionRequired = ErrorCodes.PreconditionRequired;
    public const string ClientClosedRequest = ErrorCodes.ClientClosedRequest;
    public const string InternalError = ErrorCodes.InternalError;
    public const string ExternalServiceUnavailable = ErrorCodes.ExternalServiceUnavailable;
    public const string GatewayTimeout = ErrorCodes.GatewayTimeout;
    public const string TemplateInactive = ErrorCodes.TemplateInactive;
    public const string UndeclaredTemplateVariable = ErrorCodes.UndeclaredTemplateVariable;
    public const string DatasetRowLimitExceeded = ErrorCodes.DatasetRowLimitExceeded;
    public const string InvalidSqlQuery = ErrorCodes.InvalidSqlQuery;
    public const string QuotaExceeded = ErrorCodes.QuotaExceeded;
    public const string UndefinedVariableInPreview = ErrorCodes.UndefinedVariableInPreview;
    public const string RenderEngineUnavailable = ErrorCodes.RenderEngineUnavailable;
}
