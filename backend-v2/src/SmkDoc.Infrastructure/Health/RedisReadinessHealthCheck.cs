using System.Globalization;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;

namespace SmkDoc.Infrastructure.Health;

internal sealed class RedisReadinessHealthCheck(IConnectionMultiplexer? multiplexer = null) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        if (multiplexer is null || !multiplexer.IsConnected)
        {
            return HealthCheckResult.Unhealthy("Redis multiplexer is not connected.");
        }

        try
        {
            var latency = await multiplexer.GetDatabase().PingAsync();
            return latency <= TimeSpan.FromSeconds(3)
                ? HealthCheckResult.Healthy(string.Create(CultureInfo.InvariantCulture, $"Redis ping succeeded ({latency.TotalMilliseconds:F1} ms)."))
                : HealthCheckResult.Unhealthy("Redis ping exceeded 3s readiness threshold.");
        }
        catch (RedisException ex)
        {
            return HealthCheckResult.Unhealthy("Redis readiness check failed.", ex);
        }
        catch (TimeoutException ex)
        {
            return HealthCheckResult.Unhealthy("Redis readiness check timed out.", ex);
        }
    }
}
