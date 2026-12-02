using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace SmkDoc.Infrastructure.Health;

internal sealed class GotenbergReadinessHealthCheck(IHttpClientFactory httpClientFactory) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(3));

        try
        {
            var client = httpClientFactory.CreateClient(HealthCheckServiceExtensions.GotenbergHealthClientName);
            using var response = await client.GetAsync(new Uri("/health", UriKind.Relative), cts.Token);
            return response.IsSuccessStatusCode
                ? HealthCheckResult.Healthy("Gotenberg is reachable.")
                : HealthCheckResult.Unhealthy($"Gotenberg returned HTTP {(int)response.StatusCode}.");
        }
        catch (HttpRequestException ex)
        {
            return HealthCheckResult.Unhealthy("Gotenberg readiness check failed.", ex);
        }
        catch (OperationCanceledException ex)
        {
            return HealthCheckResult.Unhealthy("Gotenberg readiness check timed out.", ex);
        }
        catch (InvalidOperationException ex)
        {
            return HealthCheckResult.Unhealthy("Gotenberg readiness client is not configured.", ex);
        }
    }
}
