using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SmkDoc.Application.Common.Exceptions;

namespace SmkDoc.Api.Security;

internal static class ProblemDetailsWriter
{
    internal const string ProblemJsonMediaType = "application/problem+json";

    public static Task WriteUnauthorizedAsync(HttpContext context, string detail)
    {
        if (!context.Response.HasStarted)
        {
            context.Response.Headers.WWWAuthenticate = "Bearer, ApiKey";
        }

        return WriteAsync(context, StatusCodes.Status401Unauthorized, PlatformErrorCodes.Unauthorized, "Unauthorized", detail);
    }

    public static Task WriteForbiddenAsync(HttpContext context, string detail) =>
        WriteAsync(context, StatusCodes.Status403Forbidden, PlatformErrorCodes.Forbidden, "Forbidden", detail);

    public static Task WriteTooManyRequestsAsync(HttpContext context, int retryAfterSeconds)
    {
        if (!context.Response.HasStarted)
        {
            context.Response.Headers.RetryAfter = Math.Max(1, retryAfterSeconds).ToString(CultureInfo.InvariantCulture);
        }

        return WriteAsync(
            context,
            StatusCodes.Status429TooManyRequests,
            PlatformErrorCodes.RateLimitExceeded,
            "Too Many Requests",
            "Rate limit exceeded. Retry after the indicated delay.");
    }

    public static Task WriteStatusCodeProblemAsync(StatusCodeContext statusCodeContext)
    {
        var context = statusCodeContext.HttpContext;
        if (context.Response.HasStarted)
        {
            return Task.CompletedTask;
        }

        var statusCode = context.Response.StatusCode;
        var (errorCode, title, detail) = statusCode switch
        {
            StatusCodes.Status404NotFound => (
                PlatformErrorCodes.NotFound,
                "Not Found",
                "The requested endpoint or resource was not found."),
            StatusCodes.Status405MethodNotAllowed => (
                PlatformErrorCodes.MethodNotAllowed,
                "Method Not Allowed",
                "The HTTP method is not supported for this endpoint."),
            StatusCodes.Status413PayloadTooLarge => (
                PlatformErrorCodes.PayloadTooLarge,
                "Payload Too Large",
                "The request payload exceeds the maximum permitted size."),
            StatusCodes.Status415UnsupportedMediaType => (
                PlatformErrorCodes.UnsupportedMediaType,
                "Unsupported Media Type",
                "The request Content-Type is not supported for this endpoint."),
            StatusCodes.Status400BadRequest => (
                PlatformErrorCodes.MalformedRequest,
                "Malformed Request",
                "The HTTP request payload could not be parsed."),
            >= 500 => (
                PlatformErrorCodes.InternalError,
                "Internal Server Error",
                "An unexpected error occurred."),
            _ => (
                PlatformErrorCodes.MalformedRequest,
                "Bad Request",
                "The HTTP request could not be processed."),
        };

        return WriteAsync(context, statusCode, errorCode, title, detail);
    }

    public static IActionResult CreateModelStateProblemResult(ActionContext actionContext)
    {
        var httpContext = actionContext.HttpContext;
        var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;
        var hasMissingRequired = TryExtractMissingRequiredPropertyErrors(actionContext.ModelState, out var missingErrors);
        var isMalformed = !hasMissingRequired && IsMalformedBodyError(actionContext.ModelState);
        var statusCode = isMalformed
            ? StatusCodes.Status400BadRequest
            : StatusCodes.Status422UnprocessableEntity;
        var errorCode = isMalformed ? PlatformErrorCodes.MalformedRequest : PlatformErrorCodes.ValidationFailed;
        var title = isMalformed ? "Malformed Request" : "Validation Failed";
        var detail = isMalformed
            ? "The HTTP request body is missing or syntactically invalid."
            : "One or more validation errors occurred.";

        var problem = new ProblemDetails
        {
            Type = BuildProblemTypeUri(errorCode),
            Title = title,
            Status = statusCode,
            Detail = detail,
            Instance = httpContext.Request.Path,
        };
        problem.Extensions["errorCode"] = errorCode;
        problem.Extensions["traceId"] = traceId;

        if (!isMalformed)
        {
            problem.Extensions["errors"] = hasMissingRequired
                ? missingErrors
                : BuildFieldErrors(actionContext.ModelState);
        }

        var result = new ObjectResult(problem)
        {
            StatusCode = statusCode,
        };
        result.ContentTypes.Add(ProblemJsonMediaType);
        return result;
    }

    private static bool TryExtractMissingRequiredPropertyErrors(
        ModelStateDictionary modelState,
        out List<object> errors)
    {
        errors = [];
        foreach (var (key, entry) in modelState)
        {
            var missingMessages = entry.Errors
                .Select(e => e.ErrorMessage)
                .Where(msg => msg.Contains("missing required properties", StringComparison.OrdinalIgnoreCase));

            foreach (var message in missingMessages)
            {
                AppendMissingPropertyErrors(key, message, errors);
            }
        }

        return errors.Count > 0;
    }

    private static void AppendMissingPropertyErrors(string key, string message, List<object> errors)
    {
        var colonIndex = message.LastIndexOf(':');
        if (colonIndex < 0 || colonIndex + 1 >= message.Length)
        {
            return;
        }

        var prefix = ToJsonPointer(key);
        var normalizedPrefix = prefix == "/" ? string.Empty : prefix;
        var rawNames = message[(colonIndex + 1)..]
            .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (var rawName in rawNames)
        {
            var cleaned = rawName.Trim().Trim('.', '\'', '"', ' ');
            if (string.IsNullOrWhiteSpace(cleaned))
            {
                continue;
            }

            var segment = NormalizePointerSegment(cleaned);
            errors.Add(new
            {
                pointer = $"{normalizedPrefix}/{segment}",
                code = "REQUIRED",
                detail = $"The '{segment}' property is required.",
            });
        }
    }

    private static bool IsMalformedBodyError(ModelStateDictionary modelState)
    {
        foreach (var (key, entry) in modelState)
        {
            if (entry.Errors.Count == 0)
            {
                continue;
            }

            if (string.IsNullOrEmpty(key)
                || string.Equals(key, "$", StringComparison.Ordinal)
                || key.StartsWith("$.", StringComparison.Ordinal)
                || string.Equals(key, "request", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (entry.Errors.Any(e =>
                e.Exception is JsonException or BadHttpRequestException
                || e.ErrorMessage.Contains("JSON", StringComparison.OrdinalIgnoreCase)
                || e.ErrorMessage.Contains("non-empty request body", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }

    private static List<object> BuildFieldErrors(ModelStateDictionary modelState)
    {
        var list = new List<object>();
        foreach (var (key, entry) in modelState)
        {
            if (entry.Errors.Count == 0)
            {
                continue;
            }

            var pointer = ToJsonPointer(key);
            foreach (var rawMessage in entry.Errors.Select(error => error.ErrorMessage))
            {
                var message = string.IsNullOrWhiteSpace(rawMessage)
                    ? "The supplied value is invalid."
                    : rawMessage;
                list.Add(new
                {
                    pointer,
                    code = "INVALID_VALUE",
                    detail = message,
                });
            }
        }

        return list;
    }

    internal static string ToJsonPointer(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || string.Equals(key, "$", StringComparison.Ordinal))
        {
            return "/";
        }

        var trimmed = key.StartsWith("$.", StringComparison.Ordinal)
            ? key[2..]
            : key.TrimStart('$');

        var flattened = trimmed.Replace("[", "/", StringComparison.Ordinal).Replace("]", string.Empty, StringComparison.Ordinal);
        var segments = flattened.Split(['.', '/'], StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
        {
            return "/";
        }

        var normalized = segments.Select(NormalizePointerSegment);
        return "/" + string.Join('/', normalized);
    }

    private static string NormalizePointerSegment(string segment)
    {
        var escaped = segment.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);
        return char.IsLetter(escaped[0])
            ? char.ToLowerInvariant(escaped[0]) + escaped[1..]
            : escaped;
    }

    private static async Task WriteAsync(
        HttpContext context,
        int statusCode,
        string errorCode,
        string title,
        string detail)
    {
        if (context.Response.HasStarted)
        {
            return;
        }

        var traceId = Activity.Current?.Id ?? context.TraceIdentifier;
        var problem = new ProblemDetails
        {
            Type = BuildProblemTypeUri(errorCode),
            Title = title,
            Status = statusCode,
            Detail = detail,
            Instance = context.Request.Path,
        };
        problem.Extensions["errorCode"] = errorCode;
        problem.Extensions["traceId"] = traceId;

        context.Response.StatusCode = statusCode;
        await context.Response.WriteAsJsonAsync(
            problem,
            options: null,
            contentType: ProblemJsonMediaType,
            cancellationToken: context.RequestAborted);
    }

    private static string BuildProblemTypeUri(string errorCode) =>
        "https://errors.smkdoc.internal/" + errorCode.ToLowerInvariant().Replace('_', '-');
}
