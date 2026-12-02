using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Application.Common.Exceptions;

public static class ExceptionClassifier
{
    public static ClassifiedError Classify(Exception exception) =>
        exception switch
        {
            BadRequestException ex => new ClassifiedError
            {
                StatusCode = 400,
                ErrorCode = ex.ErrorCode,
                Title = "Bad Request",
                Detail = ex.Message,
                RetryPolicy = WorkerRetryPolicy.Terminal,
            },
            DomainValidationException ex => new ClassifiedError
            {
                StatusCode = 422,
                ErrorCode = ex.ErrorCode,
                Title = "Validation Failed",
                Detail = ex.Message,
                RetryPolicy = WorkerRetryPolicy.Terminal,
                Errors = [.. ex.Errors.Select(e => new ErrorDetailItem(e.JsonPointer, e.Code, e.Detail))],
            },
            ValidationException ex => new ClassifiedError
            {
                StatusCode = 422,
                ErrorCode = ex.ErrorCode,
                Title = "Validation Failed",
                Detail = ex.Message,
                RetryPolicy = WorkerRetryPolicy.Terminal,
                Errors = ex.Errors,
            },
            NotFoundException ex => new ClassifiedError
            {
                StatusCode = 404,
                ErrorCode = ex.ErrorCode,
                Title = "Not Found",
                Detail = ex.Message,
                RetryPolicy = WorkerRetryPolicy.Terminal,
            },
            ResourceNotFoundException ex => new ClassifiedError
            {
                StatusCode = 404,
                ErrorCode = ex.ErrorCode,
                Title = "Not Found",
                Detail = ex.Message,
                RetryPolicy = WorkerRetryPolicy.Terminal,
            },
            ConflictException ex => new ClassifiedError
            {
                StatusCode = 409,
                ErrorCode = ex.ErrorCode,
                Title = "Conflict",
                Detail = ex.Message,
                RetryPolicy = WorkerRetryPolicy.Terminal,
                RetryAfterSeconds = string.Equals(ex.ErrorCode, ErrorCodes.IdempotencyInProgress, StringComparison.Ordinal) ? 2 : null,
            },
            BusinessRuleViolationException ex => new ClassifiedError
            {
                StatusCode = 409,
                ErrorCode = ex.ErrorCode,
                Title = "Conflict",
                Detail = ex.Message,
                RetryPolicy = WorkerRetryPolicy.Terminal,
            },
            ConcurrencyVersionMismatchException ex => new ClassifiedError
            {
                StatusCode = 412,
                ErrorCode = ex.ErrorCode,
                Title = "Precondition Failed",
                Detail = ex.Message,
                RetryPolicy = WorkerRetryPolicy.Transient,
            },
            PreconditionFailedException ex => new ClassifiedError
            {
                StatusCode = 412,
                ErrorCode = ex.ErrorCode,
                Title = "Precondition Failed",
                Detail = ex.Message,
                RetryPolicy = WorkerRetryPolicy.Transient,
            },
            PreconditionRequiredException ex => new ClassifiedError
            {
                StatusCode = 428,
                ErrorCode = ex.ErrorCode,
                Title = "Precondition Required",
                Detail = ex.Message,
                RetryPolicy = WorkerRetryPolicy.Terminal,
            },
            ForbiddenException ex => new ClassifiedError
            {
                StatusCode = 403,
                ErrorCode = ex.ErrorCode,
                Title = "Forbidden",
                Detail = ex.Message,
                RetryPolicy = WorkerRetryPolicy.Terminal,
            },
            SecurityViolationException => new ClassifiedError
            {
                StatusCode = 403,
                ErrorCode = ErrorCodes.EgressDenied,
                Title = "Forbidden",
                Detail = "Access to the requested external target is denied by security policy.",
                RetryPolicy = WorkerRetryPolicy.Terminal,
            },
            UnauthorizedAccessException => new ClassifiedError
            {
                StatusCode = 401,
                ErrorCode = ErrorCodes.Unauthorized,
                Title = "Unauthorized",
                Detail = "Authentication credentials are missing or invalid.",
                RetryPolicy = WorkerRetryPolicy.Terminal,
                RequireWwwAuthenticate = true,
            },
            ExternalServiceException => new ClassifiedError
            {
                StatusCode = 503,
                ErrorCode = ErrorCodes.ExternalServiceUnavailable,
                Title = "Service Unavailable",
                Detail = "An upstream dependency is temporarily unavailable.",
                RetryPolicy = WorkerRetryPolicy.Transient,
            },
            TimeoutException => new ClassifiedError
            {
                StatusCode = 504,
                ErrorCode = ErrorCodes.GatewayTimeout,
                Title = "Gateway Timeout",
                Detail = "An upstream operation timed out.",
                RetryPolicy = WorkerRetryPolicy.Transient,
            },
            OperationCanceledException => new ClassifiedError
            {
                StatusCode = 499,
                ErrorCode = ErrorCodes.ClientClosedRequest,
                Title = "Client Closed Request",
                Detail = "The request was canceled before completion.",
                RetryPolicy = WorkerRetryPolicy.ReQueue,
            },
            _ => new ClassifiedError
            {
                StatusCode = 500,
                ErrorCode = ErrorCodes.InternalError,
                Title = "Internal Server Error",
                Detail = "An unexpected error occurred.",
                RetryPolicy = WorkerRetryPolicy.Transient,
            },
        };
}
