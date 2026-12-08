using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Scalar.AspNetCore;
using SmkDoc.Api.Extensions;
using SmkDoc.Api.Middleware;
using SmkDoc.Api.Security;
using SmkDoc.Application;
using SmkDoc.Infrastructure;
using SmkDoc.Infrastructure.Observability;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = 5 * 1024 * 1024;
});

var entryAssemblyName = Assembly.GetEntryAssembly()?.GetName().Name;
var isDesignTimeTool = string.Equals(entryAssemblyName, "GetDocument.Insider", StringComparison.Ordinal)
    || string.Equals(entryAssemblyName, "ef", StringComparison.Ordinal);

builder.Services
    .AddApplicationServices()
    .AddInfrastructureRuntime(builder.Configuration, validateOptionsOnStart: !isDesignTimeTool)
    .AddPresentationKernel();

if (!isDesignTimeTool)
{
    builder.Services
        .AddInfrastructureObservability("SmkDoc.Api", builder.Configuration)
        .WithTracing(tracing => tracing.AddAspNetCoreInstrumentation())
        .WithMetrics(metrics => metrics.AddAspNetCoreInstrumentation());
}

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages(ProblemDetailsWriter.WriteStatusCodeProblemAsync);
app.UseForwardedHeaders();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseRouting();
app.UseMiddleware<RateLimitingMiddleware>();
app.UseAuthentication();
app.UseMiddleware<TenantResolutionMiddleware>();
app.UseAuthorization();

app.MapControllers();
app.MapPlatformHealthChecks();

await app.RunAsync();

[ExcludeFromCodeCoverage]
public partial class Program
{
    protected Program()
    {
    }
}
