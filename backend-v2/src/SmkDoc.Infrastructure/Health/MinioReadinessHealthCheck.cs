using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace SmkDoc.Infrastructure.Health;

internal sealed class MinioReadinessHealthCheck(IHttpClientFactory httpClientFactory) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(3));

        try
        {
            var client = httpClientFactory.CreateClient(HealthCheckServiceExtensions.MinioHealthClientName);
            using var response = await client.GetAsync(new Uri("/minio/health/live", UriKind.Relative), cts.Token);
            return response.IsSuccessStatusCode
                ? HealthCheckResult.Healthy("MinIO is reachable.")
                : HealthCheckResult.Unhealthy($"MinIO returned HTTP {(int)response.StatusCode}.");
        }
        catch (HttpRequestException ex)
        {
            return HealthCheckResult.Unhealthy("MinIO readiness check failed.", ex);
        }
        catch (OperationCanceledException ex)
        {
            return HealthCheckResult.Unhealthy("MinIO readiness check timed out.", ex);
        }
        catch (InvalidOperationException ex)
        {
            return HealthCheckResult.Unhealthy("MinIO readiness client is not configured.", ex);
        }
    }
}
