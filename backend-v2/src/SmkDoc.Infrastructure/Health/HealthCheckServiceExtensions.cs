using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using SmkDoc.Infrastructure.Configuration;

namespace SmkDoc.Infrastructure.Health;

[ExcludeFromCodeCoverage]
public static class HealthCheckServiceExtensions
{
    public const string ReadyTag = "ready";
    internal const string MinioHealthClientName = "Health.Minio";
    internal const string GotenbergHealthClientName = "Health.Gotenberg";

    public static IServiceCollection AddPlatformHealthChecks(this IServiceCollection services)
    {
        services.AddHttpClient(MinioHealthClientName, (sp, client) =>
        {
            var opts = sp.GetRequiredService<IOptions<MinioOptions>>().Value;
            if (!string.IsNullOrWhiteSpace(opts.Endpoint))
            {
                var scheme = opts.UseSsl ? "https" : "http";
                var endpoint = opts.Endpoint.Contains("://", StringComparison.Ordinal)
                    ? opts.Endpoint
                    : $"{scheme}://{opts.Endpoint}";
                if (Uri.TryCreate(endpoint, UriKind.Absolute, out var uri))
                {
                    client.BaseAddress = uri;
                }
            }

            client.Timeout = TimeSpan.FromSeconds(3);
        });

        services.AddHttpClient(GotenbergHealthClientName, (sp, client) =>
        {
            var opts = sp.GetRequiredService<IOptions<GotenbergOptions>>().Value;
            if (Uri.TryCreate(opts.BaseUrl, UriKind.Absolute, out var uri))
            {
                client.BaseAddress = uri;
            }

            client.Timeout = TimeSpan.FromSeconds(3);
        });

        services.AddHealthChecks()
            .AddCheck<PostgresReadinessHealthCheck>("postgresql", HealthStatus.Unhealthy, [ReadyTag], TimeSpan.FromSeconds(3))
            .AddCheck<RedisReadinessHealthCheck>("redis", HealthStatus.Unhealthy, [ReadyTag], TimeSpan.FromSeconds(3))
            .AddCheck<MinioReadinessHealthCheck>("minio", HealthStatus.Unhealthy, [ReadyTag], TimeSpan.FromSeconds(3))
            .AddCheck<GotenbergReadinessHealthCheck>("gotenberg", HealthStatus.Unhealthy, [ReadyTag], TimeSpan.FromSeconds(3));

        return services;
    }
}
