using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Scalar.AspNetCore;
using SmkDoc.Api.Extensions;
using SmkDoc.Api.Middleware;
using SmkDoc.Application;
using SmkDoc.Infrastructure;
using SmkDoc.Infrastructure.Observability;

var builder = WebApplication.CreateBuilder(args);

var isOpenApiBuildTool = string.Equals(
    Assembly.GetEntryAssembly()?.GetName().Name,
    "GetDocument.Insider",
    StringComparison.Ordinal);

builder.Services
    .AddApplicationServices()
    .AddInfrastructureRuntime(builder.Configuration, validateOptionsOnStart: !isOpenApiBuildTool)
    .AddPresentationKernel();

if (!isOpenApiBuildTool)
{
    builder.Services
        .AddInfrastructureObservability("SmkDoc.Api", builder.Configuration)
        .WithTracing(tracing => tracing.AddAspNetCoreInstrumentation())
        .WithMetrics(metrics => metrics.AddAspNetCoreInstrumentation());
}

var app = builder.Build();

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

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
