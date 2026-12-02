using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Infrastructure.Caching;
using SmkDoc.Infrastructure.Configuration;
using SmkDoc.Infrastructure.Health;
using SmkDoc.Infrastructure.Persistence;
using SmkDoc.Infrastructure.Persistence.Idempotency;
using SmkDoc.Infrastructure.Persistence.Interceptors;
using SmkDoc.Infrastructure.Security;

namespace SmkDoc.Infrastructure;

[ExcludeFromCodeCoverage]
public static class InfrastructureServiceExtensions
{
    public static IServiceCollection AddInfrastructureRuntime(
        this IServiceCollection services,
        IConfiguration configuration,
        bool validateOptionsOnStart = true)
    {
        services
            .AddPlatformOptions(validateOptionsOnStart)
            .AddInfrastructureKernel(configuration)
            .AddPlatformCaching(configuration)
            .AddPlatformHealthChecks();

        return services;
    }

    public static IServiceCollection AddInfrastructureKernel(
        this IServiceCollection services,
        IConfiguration configuration,
        string connectionStringName = "DefaultConnection")
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(PlatformJsonOptions.Default);

        services.AddScoped<AsyncLocalTenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<AsyncLocalTenantContext>());
        services.AddScoped<ITenantScope>(sp => sp.GetRequiredService<AsyncLocalTenantContext>());

        var connectionString = configuration.GetConnectionString(connectionStringName)
            ?? "Host=localhost;Port=5433;Database=smkdoc;Username=smk_app";

        services.AddSingleton(_ => new NpgsqlDataSourceBuilder(connectionString).Build());

        services.AddScoped<TenantRlsTransactionInterceptor>();
        services.AddScoped<TenantWriteEnforcementInterceptor>();
        services.AddScoped<OutboxSaveChangesInterceptor>();
        services.AddScoped<AuditSaveChangesInterceptor>();
        services.AddScoped<IdempotencySaveChangesInterceptor>();

        services.AddScoped<IIdempotencyScope, IdempotencyScope>();
        services.AddScoped<IIdempotencyStore, PostgresIdempotencyStore>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        services.AddDbContext<AppDbContext>((sp, options) =>
        {
            var dataSource = sp.GetRequiredService<NpgsqlDataSource>();
            options
                .UseNpgsql(dataSource)
                .UseSnakeCaseNamingConvention()
                .AddInterceptors(
                    sp.GetRequiredService<TenantRlsTransactionInterceptor>(),
                    sp.GetRequiredService<TenantWriteEnforcementInterceptor>(),
                    sp.GetRequiredService<OutboxSaveChangesInterceptor>(),
                    sp.GetRequiredService<AuditSaveChangesInterceptor>(),
                    sp.GetRequiredService<IdempotencySaveChangesInterceptor>());
        });

        return services;
    }
}
