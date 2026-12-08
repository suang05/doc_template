using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace SmkDoc.Api.Security;

internal static class ProblemDetailsWriter
{
    public static Task WriteUnauthorizedAsync(HttpContext context, string detail)
    {
        if (!context.Response.HasStarted)
        {
            context.Response.Headers.WWWAuthenticate = "Bearer, ApiKey";
        }

        return WriteAsync(context, StatusCodes.Status401Unauthorized, "UNAUTHORIZED", "Unauthorized", detail);
    }

    public static Task WriteForbiddenAsync(HttpContext context, string detail) =>
        WriteAsync(context, StatusCodes.Status403Forbidden, "FORBIDDEN", "Forbidden", detail);

    public static Task WriteTooManyRequestsAsync(HttpContext context, int retryAfterSeconds)
    {
        if (!context.Response.HasStarted)
        {
            context.Response.Headers.RetryAfter = Math.Max(1, retryAfterSeconds).ToString(CultureInfo.InvariantCulture);
        }

        return WriteAsync(
            context,
            StatusCodes.Status429TooManyRequests,
            "RATE_LIMIT_EXCEEDED",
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
                "NOT_FOUND",
                "Not Found",
                "The requested endpoint or resource was not found."),
            StatusCodes.Status405MethodNotAllowed => (
                "METHOD_NOT_ALLOWED",
                "Method Not Allowed",
                "The HTTP method is not supported for this endpoint."),
            StatusCodes.Status413PayloadTooLarge => (
                "PAYLOAD_TOO_LARGE",
                "Payload Too Large",
                "The request payload exceeds the maximum permitted size."),
            StatusCodes.Status415UnsupportedMediaType => (
                "UNSUPPORTED_MEDIA_TYPE",
                "Unsupported Media Type",
                "The request Content-Type is not supported for this endpoint."),
            StatusCodes.Status400BadRequest => (
                "MALFORMED_REQUEST",
                "Malformed Request",
                "The HTTP request payload could not be parsed."),
            >= 500 => (
                "INTERNAL_ERROR",
                "Internal Server Error",
                "An unexpected error occurred."),
            _ => (
                "MALFORMED_REQUEST",
                "Bad Request",
                "The HTTP request could not be processed."),
        };

        return WriteAsync(context, statusCode, errorCode, title, detail);
    }

    public static IActionResult CreateModelStateProblemResult(ActionContext actionContext)
    {
        var httpContext = actionContext.HttpContext;
        var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;
        var isMalformed = IsMalformedBodyError(actionContext.ModelState);
        var statusCode = isMalformed
            ? StatusCodes.Status400BadRequest
            : StatusCodes.Status422UnprocessableEntity;
        var errorCode = isMalformed ? "MALFORMED_REQUEST" : "VALIDATION_FAILED";
        var title = isMalformed ? "Malformed Request" : "Validation Failed";
        var detail = isMalformed
            ? "The HTTP request body is missing or syntactically invalid."
            : "One or more validation errors occurred.";

        var problem = new ProblemDetails
        {
            Type = "https://errors.smkdoc.internal/" + errorCode.ToLowerInvariant().Replace('_', '-'),
            Title = title,
            Status = statusCode,
            Detail = detail,
            Instance = httpContext.Request.Path,
        };
        problem.Extensions["errorCode"] = errorCode;
        problem.Extensions["traceId"] = traceId;

        if (!isMalformed)
        {
            problem.Extensions["errors"] = BuildFieldErrors(actionContext.ModelState);
        }

        var result = new ObjectResult(problem)
        {
            StatusCode = statusCode,
        };
        result.ContentTypes.Add("application/problem+json");
        return result;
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

    private static string ToJsonPointer(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || string.Equals(key, "$", StringComparison.Ordinal))
        {
            return "/";
        }

        var trimmed = key.StartsWith("$.", StringComparison.Ordinal) ? key[2..] : key;
        var segments = trimmed.Split('.', StringSplitOptions.RemoveEmptyEntries);
        var normalized = segments.Select(s => char.ToLowerInvariant(s[0]) + s[1..]);
        return "/" + string.Join('/', normalized);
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
            Type = "https://errors.smkdoc.internal/" + errorCode.ToLowerInvariant().Replace('_', '-'),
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
            contentType: "application/problem+json",
            cancellationToken: context.RequestAborted);
    }
}
