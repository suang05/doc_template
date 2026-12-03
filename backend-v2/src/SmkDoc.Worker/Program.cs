using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SmkDoc.Application;
using SmkDoc.Infrastructure;
using SmkDoc.Infrastructure.Configuration;
using SmkDoc.Infrastructure.Observability;
using SmkDoc.Worker.Workers;

namespace SmkDoc.Worker;

[ExcludeFromCodeCoverage]
public static class Program
{
    public static async Task Main(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);

        builder.Services
            .AddApplicationServices()
            .AddInfrastructureRuntime(builder.Configuration, validateOptionsOnStart: true)
            .AddInfrastructureObservability("SmkDoc.Worker", builder.Configuration);

        builder.Services.Configure<HostOptions>(options =>
            options.ShutdownTimeout = TimeSpan.FromSeconds(30));

        var workerOptions = builder.Configuration
            .GetSection(WorkerOptions.SectionName)
            .Get<WorkerOptions>() ?? new WorkerOptions();

        var roles = new HashSet<string>(workerOptions.EffectiveRoles, StringComparer.OrdinalIgnoreCase);
        if (roles.Contains("BatchJobProcessor"))
        {
            builder.Services.AddHostedService<DocumentJobWorker>();
        }

        if (roles.Contains("OutboxRelay"))
        {
            builder.Services.AddHostedService<OutboxRelayWorker>();
        }

        if (roles.Contains("RetentionCleanup"))
        {
            builder.Services.AddHostedService<RetentionCleanupWorker>();
        }

        using var host = builder.Build();
        await host.RunAsync();
    }
}
