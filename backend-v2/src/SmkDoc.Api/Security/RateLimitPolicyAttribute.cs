namespace SmkDoc.Api.Security;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = true, AllowMultiple = false)]
public sealed class RateLimitPolicyAttribute(string policyName, int permitLimit, int windowSeconds) : Attribute
{
    public string PolicyName { get; } = policyName;

    public int PermitLimit { get; } = permitLimit;

    public int WindowSeconds { get; } = windowSeconds;

    public TimeSpan Window => TimeSpan.FromSeconds(WindowSeconds);
}
