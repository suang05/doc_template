using SmkDoc.Api.Security;
using SmkDoc.Application.Common.Interfaces;

namespace SmkDoc.Api.Middleware;

public sealed partial class RateLimitingMiddleware(
    RequestDelegate next,
    ILogger<RateLimitingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context, IRateLimitPolicyEvaluator evaluator)
    {
        var policy = context.GetEndpoint()?.Metadata.GetMetadata<RateLimitPolicyAttribute>();
        if (policy is null)
        {
            await next(context);
            return;
        }

        var partitionKey = ResolvePartitionKey(context);
        var decision = await evaluator.EvaluateAsync(
            policy.PolicyName,
            partitionKey,
            policy.PermitLimit,
            policy.Window,
            context.RequestAborted);

        if (!decision.Allowed)
        {
            LogRateLimitExceeded(logger, policy.PolicyName, partitionKey, decision.RetryAfterSeconds);
            await ProblemDetailsWriter.WriteTooManyRequestsAsync(context, decision.RetryAfterSeconds);
            return;
        }

        await next(context);
    }

    private static string ResolvePartitionKey(HttpContext context) =>
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Rate limit exceeded for policy '{Policy}' on partition '{PartitionKey}' (Retry-After: {RetryAfterSeconds}s).")]
    private static partial void LogRateLimitExceeded(
        ILogger logger,
        string policy,
        string partitionKey,
        int retryAfterSeconds);
}
