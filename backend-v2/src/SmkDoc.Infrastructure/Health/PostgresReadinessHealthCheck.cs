using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace SmkDoc.Infrastructure.Health;

internal sealed class PostgresReadinessHealthCheck(NpgsqlDataSource dataSource) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(3));

        try
        {
            await using var conn = await dataSource.OpenConnectionAsync(cts.Token);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT 1;";
            _ = await cmd.ExecuteScalarAsync(cts.Token);
            return HealthCheckResult.Healthy("PostgreSQL is reachable.");
        }
        catch (NpgsqlException ex)
        {
            return HealthCheckResult.Unhealthy("PostgreSQL readiness check failed.", ex);
        }
        catch (OperationCanceledException ex)
        {
            return HealthCheckResult.Unhealthy("PostgreSQL readiness check timed out.", ex);
        }
        catch (TimeoutException ex)
        {
            return HealthCheckResult.Unhealthy("PostgreSQL readiness check timed out.", ex);
        }
    }
}
