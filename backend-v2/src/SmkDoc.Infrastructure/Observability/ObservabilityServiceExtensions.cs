using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace SmkDoc.Infrastructure.Observability;

[ExcludeFromCodeCoverage]
public static class ObservabilityServiceExtensions
{
    public static IOpenTelemetryBuilder AddInfrastructureObservability(
        this IServiceCollection services,
        string serviceName,
        IConfiguration configuration)
    {
        var otlpEndpoint = configuration["OTEL_EXPORTER_OTLP_ENDPOINT"];
        var hasOtlp = !string.IsNullOrWhiteSpace(otlpEndpoint) && Uri.TryCreate(otlpEndpoint, UriKind.Absolute, out _);

        return services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName))
            .WithTracing(tracing =>
            {
                tracing
                    .AddSource(PlatformTelemetry.ActivitySourceName)
                    .AddHttpClientInstrumentation();

                if (hasOtlp)
                {
                    tracing.AddOtlpExporter();
                }
            })
            .WithMetrics(metrics =>
            {
                metrics
                    .AddMeter(PlatformTelemetry.MeterName)
                    .AddHttpClientInstrumentation();

                if (hasOtlp)
                {
                    metrics.AddOtlpExporter();
                }
            });
    }
}
