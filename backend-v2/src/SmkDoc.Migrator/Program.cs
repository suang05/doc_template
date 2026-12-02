using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmkDoc.Infrastructure;
using SmkDoc.Infrastructure.Persistence;

namespace SmkDoc.Migrator;

[ExcludeFromCodeCoverage]
public static partial class Program
{
    public static async Task<int> Main(string[] args)
    {
        var runMigrate = args.Contains("--migrate", StringComparer.OrdinalIgnoreCase);
        var runSeedAdmin = args.Contains("--seed-admin", StringComparer.OrdinalIgnoreCase);

        if (!runMigrate && !runSeedAdmin)
        {
            await Console.Error.WriteLineAsync("Usage: SmkDoc.Migrator [--migrate] [--seed-admin]");
            return 2;
        }

        var builder = Host.CreateApplicationBuilder(args);
        var migratorConnection = builder.Configuration.GetConnectionString("MigratorConnection");
        if (string.IsNullOrWhiteSpace(migratorConnection))
        {
            await Console.Error.WriteLineAsync("Missing required configuration: ConnectionStrings__MigratorConnection.");
            return 1;
        }

        builder.Services.AddInfrastructureKernel(builder.Configuration, "MigratorConnection");
        if (runSeedAdmin)
        {
            builder.Services
                .AddOptions<BootstrapOptions>()
                .BindConfiguration(BootstrapOptions.SectionName)
                .ValidateDataAnnotations()
                .ValidateOnStart();
        }

        builder.Services.AddScoped<ISuperAdminBootstrapRunner, SuperAdminBootstrapRunner>();

        using var host = builder.Build();
        using var scope = host.Services.CreateScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("SmkDoc.Migrator");

        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        if (runMigrate)
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            LogMigrationStarting(logger);
            await dbContext.Database.MigrateAsync(cts.Token);
            LogMigrationCompleted(logger);
        }

        if (runSeedAdmin)
        {
            var bootstrapOptions = scope.ServiceProvider.GetRequiredService<IOptions<BootstrapOptions>>().Value;
            var seeder = scope.ServiceProvider.GetRequiredService<ISuperAdminBootstrapRunner>();
            await seeder.SeedIfEmptyAsync(bootstrapOptions, cts.Token);
        }

        return 0;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Applying EF Core PostgreSQL migrations as smk_migrator...")]
    private static partial void LogMigrationStarting(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "EF Core PostgreSQL migrations applied successfully.")]
    private static partial void LogMigrationCompleted(ILogger logger);
}
