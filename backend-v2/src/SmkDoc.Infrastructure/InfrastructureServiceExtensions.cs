using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Minio;
using Npgsql;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Application.Features.Identity.Abstractions;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Application.Features.Tenancy.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Identity;
using SmkDoc.Domain.Integration;
using SmkDoc.Domain.Tenancy;
using SmkDoc.Infrastructure.Caching;
using SmkDoc.Infrastructure.Configuration;
using SmkDoc.Infrastructure.ExternalData;
using SmkDoc.Infrastructure.Health;
using SmkDoc.Infrastructure.Persistence;
using SmkDoc.Infrastructure.Persistence.Auth;
using SmkDoc.Infrastructure.Persistence.Idempotency;
using SmkDoc.Infrastructure.Persistence.Interceptors;
using SmkDoc.Infrastructure.Persistence.ReadModels;
using SmkDoc.Infrastructure.Persistence.Repositories;
using SmkDoc.Infrastructure.Rendering;
using SmkDoc.Infrastructure.Security;
using SmkDoc.Infrastructure.Storage;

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
        services.AddScoped<TenantReadModel>();
        services.AddScoped<ITenantReadModel>(sp => sp.GetRequiredService<TenantReadModel>());
        services.AddScoped<ITenantQuotaReader>(sp => sp.GetRequiredService<TenantReadModel>());
        services.AddScoped<IAuditLogReadModel, AuditLogReadModel>();
        services.AddScoped<IIdentityReadModel, IdentityReadModel>();
        services.AddScoped<ITenantStatusReader, CachedTenantStatusReader>();
        services.AddScoped<IUserStatusReader, CachedUserStatusReader>();
        services.AddScoped<IApiKeyAuthenticator, PostgresApiKeyAuthenticator>();
        services.AddScoped<IUserMembershipReader, PostgresUserMembershipReader>();
        services.AddScoped<IRefreshTokenStore, PostgresRefreshTokenStore>();

        // Object Storage & Local Font Cache
        services.AddSingleton(sp =>
        {
            var opts = sp.GetRequiredService<IOptions<MinioOptions>>().Value;
            var missingConfig = string.IsNullOrWhiteSpace(opts.Endpoint)
                || string.IsNullOrWhiteSpace(opts.AccessKey)
                || string.IsNullOrWhiteSpace(opts.SecretKey);

            if (missingConfig && !allowMissingConnectionString)
            {
                throw new InvalidOperationException(
                    "Required MinIO configuration ('Minio:Endpoint', 'Minio:AccessKey', 'Minio:SecretKey') is not configured.");
            }

            var endpoint = string.IsNullOrWhiteSpace(opts.Endpoint) ? "127.0.0.1:9000" : opts.Endpoint;
            var accessKey = string.IsNullOrWhiteSpace(opts.AccessKey) ? "placeholder" : opts.AccessKey;
            var secretKey = string.IsNullOrWhiteSpace(opts.SecretKey) ? "placeholder" : opts.SecretKey;

            var client = new MinioClient()
                .WithEndpoint(endpoint)
                .WithCredentials(accessKey, secretKey);

            if (opts.UseSsl)
            {
                client = client.WithSSL();
            }

            return client.Build();
        });
        services.AddKeyedSingleton(MinioResiliencePipeline.ServiceKey, (_, _) => MinioResiliencePipeline.Create());
        services.AddSingleton<IStoragePort, MinioStorageAdapter>();
        services.AddSingleton<LocalFontCache>();

        // Authoring Persistence & Asset Services
        services.AddScoped<ITemplateRepository, TemplateRepository>();
        services.AddScoped<IFontRepository, FontRepository>();
        services.AddScoped<AuthoringReadModel>();
        services.AddScoped<ITemplateReadModel>(sp => sp.GetRequiredService<AuthoringReadModel>());
        services.AddScoped<IFontReadModel>(sp => sp.GetRequiredService<AuthoringReadModel>());
        services.AddScoped<ITemplateAssetIngestor, TemplateAssetIngestor>();
        services.AddScoped<IFontAssetIngestor, FontAssetIngestor>();
        services.AddScoped<IStagedTemplateStore, RedisStagedTemplateStore>();
        services.AddScoped<IAuthoringCacheInvalidator, AuthoringCacheInvalidator>();

        // Integration Persistence, SSRF Pinning & Multi-DB Read-Only Drivers
        services.AddScoped<IDataConnectionRepository, DataConnectionRepository>();
        services.AddScoped<IDatasetRepository, DatasetRepository>();
        services.AddScoped<IntegrationReadModel>();
        services.AddScoped<IIntegrationReadModel>(sp => sp.GetRequiredService<IntegrationReadModel>());
        services.AddScoped<IDatasetAliasLookup>(sp => sp.GetRequiredService<IntegrationReadModel>());
        services.AddSingleton<ISqlQueryGuard, SqlReadOnlyAstGuard>();
        services.AddSingleton<IDnsAddressResolver, SystemDnsAddressResolver>();
        services.AddSingleton<ITenantEgressCidrReader, PostgresTenantEgressCidrReader>();
        services.AddSingleton<IConnectionHostValidator, ConnectionHostValidator>();
        services.AddSingleton<ISqlDriverStrategy, PostgreSqlDriverStrategy>();
        services.AddSingleton<ISqlDriverStrategy, MySqlDriverStrategy>();
        services.AddSingleton<ISqlDriverStrategy, SqlServerDriverStrategy>();
        services.AddSingleton<SqlDriverStrategyRegistry>();
        services.AddScoped<IDataConnectionTester, DataConnectionTester>();
        services.AddScoped<IDatasetExecutionPort, DatasetExecutionAdapter>();
        services.AddScoped<IDatasetCacheInvalidator, DatasetCacheInvalidator>();

        services.AddRenderingAndWorkerServices(allowMissingConnectionString);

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
