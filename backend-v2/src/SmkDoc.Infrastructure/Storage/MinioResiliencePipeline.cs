using System.Threading.RateLimiting;
using Minio.Exceptions;
using Polly;
using Polly.CircuitBreaker;
using Polly.Retry;

namespace SmkDoc.Infrastructure.Storage;

public static class MinioResiliencePipeline
{
    public const string ServiceKey = "minio";

    public static ResiliencePipeline Create()
    {
        var transientPredicate = new PredicateBuilder()
            .Handle<MinioException>(ex => ex is not ObjectNotFoundException and not BucketNotFoundException)
            .Handle<HttpRequestException>()
            .Handle<IOException>();

        return new ResiliencePipelineBuilder()
            .AddConcurrencyLimiter(new ConcurrencyLimiterOptions
            {
                PermitLimit = 16,
                QueueLimit = 32,
            })
            .AddTimeout(TimeSpan.FromSeconds(30))
            .AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = 2,
                BackoffType = DelayBackoffType.Exponential,
                Delay = TimeSpan.FromMilliseconds(300),
                UseJitter = true,
                ShouldHandle = transientPredicate,
            })
            .AddCircuitBreaker(new CircuitBreakerStrategyOptions
            {
                SamplingDuration = TimeSpan.FromSeconds(30),
                FailureRatio = 0.5,
                MinimumThroughput = 20,
                BreakDuration = TimeSpan.FromSeconds(15),
                ShouldHandle = transientPredicate,
            })
            .AddTimeout(TimeSpan.FromSeconds(15))
            .Build();
    }
}
