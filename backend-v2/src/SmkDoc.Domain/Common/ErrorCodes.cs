namespace SmkDoc.Domain.Common;

public static class ErrorCodes
{
    public const string MalformedRequest = "MALFORMED_REQUEST";
    public const string TenantContextRequired = "TENANT_CONTEXT_REQUIRED";
    public const string TenantContextMismatch = "TENANT_CONTEXT_MISMATCH";
    public const string Unauthorized = "UNAUTHORIZED";
    public const string Forbidden = "FORBIDDEN";
    public const string InsufficientKeyScope = "INSUFFICIENT_KEY_SCOPE";
    public const string TenantSuspended = "TENANT_SUSPENDED";
    public const string EgressDenied = "EGRESS_DENIED";
    public const string NotFound = "NOT_FOUND";
    public const string ResourceConflict = "RESOURCE_CONFLICT";
    public const string DuplicateSlug = "DUPLICATE_SLUG";
    public const string DuplicateDocumentRef = "DUPLICATE_DOCUMENT_REF";
    public const string IdempotencyInProgress = "IDEMPOTENCY_IN_PROGRESS";
    public const string PreconditionFailed = "PRECONDITION_FAILED";
    public const string PayloadTooLarge = "PAYLOAD_TOO_LARGE";
    public const string UnsupportedMediaType = "UNSUPPORTED_MEDIA_TYPE";
    public const string ValidationFailed = "VALIDATION_FAILED";
    public const string SchemaValidationFailed = "SCHEMA_VALIDATION_FAILED";
    public const string UnsupportedFormat = "UNSUPPORTED_FORMAT";
    public const string IdempotencyKeyReused = "IDEMPOTENCY_KEY_REUSED";
    public const string PreconditionRequired = "PRECONDITION_REQUIRED";
    public const string RateLimitExceeded = "RATE_LIMIT_EXCEEDED";
    public const string ClientClosedRequest = "CLIENT_CLOSED_REQUEST";
    public const string InternalError = "INTERNAL_ERROR";
    public const string ExternalServiceUnavailable = "EXTERNAL_SERVICE_UNAVAILABLE";
    public const string GatewayTimeout = "GATEWAY_TIMEOUT";
    public const string TemplateInactive = "TEMPLATE_INACTIVE";
    public const string UndeclaredTemplateVariable = "UNDECLARED_TEMPLATE_VARIABLE";
    public const string DatasetRowLimitExceeded = "DATASET_ROW_LIMIT_EXCEEDED";
    public const string InvalidSqlQuery = "INVALID_SQL_QUERY";
    public const string QuotaExceeded = "QUOTA_EXCEEDED";
    public const string UndefinedVariableInPreview = "UNDEFINED_VARIABLE_IN_PREVIEW";
    public const string RenderEngineUnavailable = "RENDER_ENGINE_UNAVAILABLE";
}
