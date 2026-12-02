using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Identity.Abstractions;
using SmkDoc.Application.Features.Tenancy.Abstractions;
using SmkDoc.Domain.Identity;
using SmkDoc.Domain.Tenancy;
using SmkDoc.Infrastructure.Caching;
using SmkDoc.Infrastructure.Configuration;
using SmkDoc.Infrastructure.Health;
using SmkDoc.Infrastructure.Persistence;
using SmkDoc.Infrastructure.Persistence.Auth;
using SmkDoc.Infrastructure.Persistence.Idempotency;
using SmkDoc.Infrastructure.Persistence.Interceptors;
using SmkDoc.Infrastructure.Persistence.ReadModels;
using SmkDoc.Infrastructure.Persistence.Repositories;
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
            .AddInfrastructureKernel(configuration, allowMissingConnectionString: !validateOptionsOnStart)
            .AddPlatformCaching(configuration)
            .AddPlatformHealthChecks();

        return services;
    }

    public static IServiceCollection AddInfrastructureKernel(
        this IServiceCollection services,
        IConfiguration configuration,
        string connectionStringName = "DefaultConnection",
        bool allowMissingConnectionString = false)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(PlatformJsonOptions.Default);

        services.AddScoped<AsyncLocalTenantContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<AsyncLocalTenantContext>());
        services.AddScoped<ITenantScope>(sp => sp.GetRequiredService<AsyncLocalTenantContext>());
        services.AddScoped<IRequestTenantBinder>(sp => sp.GetRequiredService<AsyncLocalTenantContext>());

        var connectionString = configuration.GetConnectionString(connectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            if (!allowMissingConnectionString)
            {
                throw new InvalidOperationException(
                    $"Required PostgreSQL connection string 'ConnectionStrings:{connectionStringName}' is not configured.");
            }

            connectionString = "Host=127.0.0.1;Port=5432;Database=openapi_build_placeholder;Username=smk_app";
        }

        services.AddSingleton(_ => new NpgsqlDataSourceBuilder(connectionString).Build());

        services.AddScoped<TenantRlsTransactionInterceptor>();
        services.AddScoped<TenantWriteEnforcementInterceptor>();
        services.AddScoped<OutboxSaveChangesInterceptor>();
        services.AddScoped<AuditSaveChangesInterceptor>();
        services.AddScoped<IdempotencySaveChangesInterceptor>();

        services.AddScoped<IIdempotencyScope, IdempotencyScope>();
        services.AddScoped<IIdempotencyStore, PostgresIdempotencyStore>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();

        // Security & Crypto Primitives
        services.AddSingleton<ISecretEncryptor, AesGcmSecretEncryptor>();
        services.AddSingleton<IPasswordHasher, BcryptPasswordHasher>();
        services.AddSingleton<IApiKeyCrypto, HmacApiKeyCrypto>();
        services.AddSingleton<ITokenIssuer, JwtTokenIssuer>();
        services.AddSingleton<IEgressRuntimePolicy, EgressRuntimePolicy>();

        // Tenancy & Identity Persistence
        services.AddScoped<ITenantRepository, TenantRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IApiKeyRepository, ApiKeyRepository>();
        services.AddScoped<ITenantReadModel, TenantReadModel>();
        services.AddScoped<IAuditLogReadModel, AuditLogReadModel>();
        services.AddScoped<IIdentityReadModel, IdentityReadModel>();
        services.AddScoped<ITenantStatusReader, CachedTenantStatusReader>();
        services.AddScoped<IUserStatusReader, CachedUserStatusReader>();
        services.AddScoped<IApiKeyAuthenticator, PostgresApiKeyAuthenticator>();
        services.AddScoped<IUserMembershipReader, PostgresUserMembershipReader>();
        services.AddScoped<IRefreshTokenStore, PostgresRefreshTokenStore>();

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
