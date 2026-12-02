using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using SmkDoc.Api.Contracts.Common;
using SmkDoc.Infrastructure.Health;

namespace SmkDoc.Api.Extensions;

[ExcludeFromCodeCoverage]
public static class HealthEndpointExtensions
{
    public static IEndpointRouteBuilder MapPlatformHealthChecks(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/health/ready", async (HealthCheckService healthCheckService, CancellationToken ct) =>
            {
                var report = await healthCheckService.CheckHealthAsync(
                    check => check.Tags.Contains(HealthCheckServiceExtensions.ReadyTag),
                    ct);

                var checks = report.Entries.ToDictionary(
                    entry => entry.Key,
                    entry => new HealthCheckEntryResponse(
                        entry.Value.Status.ToString(),
                        Math.Round(entry.Value.Duration.TotalMilliseconds, 1),
                        entry.Value.Description),
                    StringComparer.Ordinal);

                var payload = new HealthReadyResponse(
                    report.Status.ToString(),
                    Math.Round(report.TotalDuration.TotalMilliseconds, 1),
                    checks);

                return report.Status == HealthStatus.Healthy
                    ? Results.Ok(payload)
                    : Results.Json(payload, statusCode: StatusCodes.Status503ServiceUnavailable);
            })
            .AllowAnonymous()
            .WithName("System_HealthReady")
            .WithSummary("Readiness probe verifying PostgreSQL, Redis, MinIO, and Gotenberg dependencies.")
            .WithTags("Health")
            .Produces<HealthReadyResponse>(StatusCodes.Status200OK)
            .Produces<HealthReadyResponse>(StatusCodes.Status503ServiceUnavailable);

        return endpoints;
    }
}
