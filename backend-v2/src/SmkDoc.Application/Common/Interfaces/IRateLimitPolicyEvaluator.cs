namespace SmkDoc.Application.Common.Interfaces;

public interface IRateLimitPolicyEvaluator
{
    ValueTask<RateLimitDecision> EvaluateAsync(
        string policyName,
        string partitionKey,
        int permitLimit,
        TimeSpan window,
        CancellationToken ct);
}
