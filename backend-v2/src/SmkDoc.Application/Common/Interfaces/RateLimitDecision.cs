namespace SmkDoc.Application.Common.Interfaces;

public sealed record RateLimitDecision(bool Allowed, int RetryAfterSeconds);
