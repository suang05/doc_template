using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using SmkDoc.Api.Security;
using SmkDoc.Application.Common.Exceptions;

namespace SmkDoc.Api.Middleware;

public sealed partial class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;

        if (httpContext.Response.HasStarted)
        {
            LogResponseAlreadyStarted(logger, traceId, exception.GetType().Name);
            httpContext.Abort();
            return true;
        }

        var classified = ClassifyHttpException(exception, httpContext.RequestAborted.IsCancellationRequested);
        LogClassifiedException(classified, traceId, exception);

        if (classified.StatusCode == 499)
        {
            httpContext.Response.StatusCode = 499;
            return true;
        }

        if (classified.RetryAfterSeconds is { } retryAfter)
        {
            httpContext.Response.Headers.RetryAfter = retryAfter.ToString(CultureInfo.InvariantCulture);
        }

        if (classified.RequireWwwAuthenticate)
        {
            httpContext.Response.Headers.WWWAuthenticate = "Bearer, ApiKey";
        }

        var problem = new ProblemDetails
        {
            Type = BuildProblemTypeUri(classified.ErrorCode),
            Title = classified.Title,
            Status = classified.StatusCode,
            Detail = classified.Detail,
            Instance = httpContext.Request.Path,
        };
        problem.Extensions["errorCode"] = classified.ErrorCode;
        problem.Extensions["traceId"] = traceId;

        if (classified.Errors is { Count: > 0 })
        {
            problem.Extensions["errors"] = classified.Errors;
        }

        httpContext.Response.StatusCode = classified.StatusCode;
        await httpContext.Response.WriteAsJsonAsync(
            problem,
            options: null,
            contentType: ProblemDetailsWriter.ProblemJsonMediaType,
            cancellationToken: cancellationToken);
        return true;
    }

    private static ClassifiedError ClassifyHttpException(Exception exception, bool requestAborted)
    {
        if (exception is OperationCanceledException)
        {
            if (requestAborted)
            {
                return ExceptionClassifier.Classify(exception);
            }

            if (exception is TaskCanceledException)
            {
                return new ClassifiedError
                {
                    StatusCode = StatusCodes.Status504GatewayTimeout,
                    ErrorCode = PlatformErrorCodes.GatewayTimeout,
                    Title = "Gateway Timeout",
                    Detail = "An upstream dependency timed out before completing the request.",
                    RetryPolicy = WorkerRetryPolicy.Transient,
                };
            }

            return new ClassifiedError
            {
                StatusCode = StatusCodes.Status500InternalServerError,
                ErrorCode = PlatformErrorCodes.InternalError,
                Title = "Internal Server Error",
                Detail = "An unexpected error occurred.",
                RetryPolicy = WorkerRetryPolicy.Transient,
            };
        }

        if (exception is BadHttpRequestException badHttp)
        {
            if (badHttp.StatusCode == StatusCodes.Status413PayloadTooLarge)
            {
                return new ClassifiedError
                {
                    StatusCode = StatusCodes.Status413PayloadTooLarge,
                    ErrorCode = PlatformErrorCodes.PayloadTooLarge,
                    Title = "Payload Too Large",
                    Detail = "The request payload exceeds the maximum permitted size.",
                    RetryPolicy = WorkerRetryPolicy.Terminal,
                };
            }

            if (badHttp.StatusCode == StatusCodes.Status415UnsupportedMediaType)
            {
                return new ClassifiedError
                {
                    StatusCode = StatusCodes.Status415UnsupportedMediaType,
                    ErrorCode = PlatformErrorCodes.UnsupportedMediaType,
                    Title = "Unsupported Media Type",
                    Detail = "The request Content-Type is not supported for this endpoint.",
                    RetryPolicy = WorkerRetryPolicy.Terminal,
                };
            }

            return new ClassifiedError
            {
                StatusCode = StatusCodes.Status400BadRequest,
                ErrorCode = PlatformErrorCodes.MalformedRequest,
                Title = "Malformed Request",
                Detail = "The HTTP request payload could not be parsed.",
                RetryPolicy = WorkerRetryPolicy.Terminal,
            };
        }

        if (exception is InvalidDataException invalidData)
        {
            return ClassifyInvalidDataException(invalidData);
        }

        if (exception is JsonException)
        {
            return new ClassifiedError
            {
                StatusCode = StatusCodes.Status400BadRequest,
                ErrorCode = PlatformErrorCodes.MalformedRequest,
                Title = "Malformed Request",
                Detail = "The JSON request body is syntactically invalid.",
                RetryPolicy = WorkerRetryPolicy.Terminal,
            };
        }

        return ExceptionClassifier.Classify(exception);
    }

    private static ClassifiedError ClassifyInvalidDataException(InvalidDataException exception)
    {
        var message = exception.Message;
        if (message.Contains("length limit", StringComparison.OrdinalIgnoreCase)
            || message.Contains("exceeded", StringComparison.OrdinalIgnoreCase)
            || message.Contains("too large", StringComparison.OrdinalIgnoreCase))
        {
            return new ClassifiedError
            {
                StatusCode = StatusCodes.Status413PayloadTooLarge,
                ErrorCode = PlatformErrorCodes.PayloadTooLarge,
                Title = "Payload Too Large",
                Detail = "The multipart request payload exceeds the maximum permitted size.",
                RetryPolicy = WorkerRetryPolicy.Terminal,
            };
        }

        return new ClassifiedError
        {
            StatusCode = StatusCodes.Status400BadRequest,
            ErrorCode = PlatformErrorCodes.MalformedRequest,
            Title = "Malformed Request",
            Detail = "The multipart request payload is malformed or incomplete.",
            RetryPolicy = WorkerRetryPolicy.Terminal,
        };
    }

    private void LogClassifiedException(ClassifiedError classified, string traceId, Exception exception)
    {
        if (classified.StatusCode == 499)
        {
            LogClientCanceled(logger, traceId);
            return;
        }

        if (classified.StatusCode >= 500)
        {
            LogServerError(logger, classified.ErrorCode, traceId, exception);
            return;
        }

        LogClientError(logger, classified.ErrorCode, traceId, exception.Message);
    }

    private static string BuildProblemTypeUri(string errorCode) =>
        "https://errors.smkdoc.internal/" + errorCode.ToLowerInvariant().Replace('_', '-');

    [LoggerMessage(Level = LogLevel.Debug, Message = "Client canceled request before completion (TraceId: {TraceId})")]
    private static partial void LogClientCanceled(ILogger logger, string traceId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Handled 4xx [{ErrorCode}] (TraceId: {TraceId}): {Message}")]
    private static partial void LogClientError(ILogger logger, string errorCode, string traceId, string message);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled 5xx [{ErrorCode}] (TraceId: {TraceId})")]
    private static partial void LogServerError(ILogger logger, string errorCode, string traceId, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Exception {ExceptionType} occurred after HTTP response started (TraceId: {TraceId}); aborting connection.")]
    private static partial void LogResponseAlreadyStarted(ILogger logger, string traceId, string exceptionType);
}
