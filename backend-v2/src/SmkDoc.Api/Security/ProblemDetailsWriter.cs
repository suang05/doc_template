using System.Diagnostics;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;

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
