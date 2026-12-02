using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Infrastructure.Configuration;
using StackExchange.Redis;

namespace SmkDoc.Infrastructure.Caching;

public sealed partial class RedisRateLimitPolicyEvaluator(
    IOptions<RedisOptions> redisOptions,
    TimeProvider timeProvider,
    ILogger<RedisRateLimitPolicyEvaluator> logger,
    IConnectionMultiplexer? multiplexer = null) : IRateLimitPolicyEvaluator
{
    private const string FixedWindowLuaScript =
        """
        local current = redis.call('INCR', KEYS[1])
        if current == 1 then
            redis.call('PEXPIRE', KEYS[1], ARGV[1])
        end
        local ttl = redis.call('PTTL', KEYS[1])
        return {current, ttl}
        """;

    private readonly ConcurrentDictionary<string, LocalWindowCounter> _localWindows = new(StringComparer.Ordinal);

    public async ValueTask<RateLimitDecision> EvaluateAsync(
        string policyName,
        string partitionKey,
        int permitLimit,
        TimeSpan window,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var prefix = string.IsNullOrWhiteSpace(redisOptions.Value.InstanceName)
            ? "smk:"
            : redisOptions.Value.InstanceName;
        var fullKey = $"{prefix}{CacheKeys.RateLimit(policyName, partitionKey)}";

        if (multiplexer is null)
        {
            return EvaluateLocal(fullKey, permitLimit, window);
        }

        try
        {
            var db = multiplexer.GetDatabase();
            var windowMs = Math.Max(1000L, (long)window.TotalMilliseconds);
            var rawResult = (RedisResult[]?)await db.ScriptEvaluateAsync(
                FixedWindowLuaScript,
                [(RedisKey)fullKey],
                [windowMs]);

            if (rawResult is not { Length: 2 })
            {
                return new RateLimitDecision(true, 0);
            }

            var currentCount = (long)rawResult[0];
            var remainingMs = Math.Max(1000L, (long)rawResult[1]);
            if (currentCount <= permitLimit)
            {
                return new RateLimitDecision(true, 0);
            }

            var retryAfterSeconds = (int)Math.Ceiling(remainingMs / 1000.0);
            return new RateLimitDecision(false, Math.Max(1, retryAfterSeconds));
        }
        catch (RedisException ex)
        {
            LogRedisRateLimitFailOpen(logger, policyName, ex.Message);
            return new RateLimitDecision(true, 0);
        }
        catch (TimeoutException ex)
        {
            LogRedisRateLimitFailOpen(logger, policyName, ex.Message);
            return new RateLimitDecision(true, 0);
        }
    }

    private RateLimitDecision EvaluateLocal(string key, int permitLimit, TimeSpan window)
    {
        var now = timeProvider.GetUtcNow();
        var counter = _localWindows.GetOrAdd(key, _ => new LocalWindowCounter(now.Add(window)));

        lock (counter)
        {
            if (now >= counter.ResetAt)
            {
                counter.Count = 0;
                counter.ResetAt = now.Add(window);
            }

            counter.Count++;
            if (counter.Count <= permitLimit)
            {
                return new RateLimitDecision(true, 0);
            }

            var remaining = Math.Max(1, (int)Math.Ceiling((counter.ResetAt - now).TotalSeconds));
            return new RateLimitDecision(false, remaining);
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Redis rate limiter unavailable for policy '{Policy}'; failing open ({Reason}).")]
    private static partial void LogRedisRateLimitFailOpen(
        ILogger logger,
        string policy,
        string reason);

    private sealed class LocalWindowCounter(DateTimeOffset resetAt)
    {
        public int Count { get; set; }

        public DateTimeOffset ResetAt { get; set; } = resetAt;
    }
}
