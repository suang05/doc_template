using Microsoft.EntityFrameworkCore;
using Npgsql;
using Respawn;
using Respawn.Graph;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Infrastructure.Persistence;
using SmkDoc.Infrastructure.Persistence.Idempotency;
using SmkDoc.Infrastructure.Persistence.Interceptors;
using SmkDoc.Infrastructure.Security;
using Testcontainers.PostgreSql;
using Xunit;

namespace SmkDoc.IntegrationTests.Fixtures;

public sealed class PostgresIntegrationFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine")
        .WithDatabase("smkdoc_test")
        .WithUsername("postgres")
        .WithPassword("postgres_admin_test")
        .Build();

    private Respawner? _respawner;

    public string MigratorConnectionString { get; private set; } = string.Empty;

    public string AppConnectionString { get; private set; } = string.Empty;

    public NpgsqlDataSource AppDataSource { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        var adminCs = _container.GetConnectionString();
        await ProvisionRolesAsync(adminCs);

        var adminBuilder = new NpgsqlConnectionStringBuilder(adminCs);
        MigratorConnectionString = new NpgsqlConnectionStringBuilder(adminCs)
        {
            Username = "smk_migrator",
            Password = "smk_migrator_test_pw",
        }.ConnectionString;

        AppConnectionString = new NpgsqlConnectionStringBuilder(adminCs)
        {
            Username = "smk_app",
            Password = "smk_app_test_pw",
            Host = adminBuilder.Host,
            Port = adminBuilder.Port,
        }.ConnectionString;

        await using (var migratorContext = CreateMigratorDbContext())
        {
            await migratorContext.Database.MigrateAsync();
        }

        AppDataSource = new NpgsqlDataSourceBuilder(AppConnectionString).Build();

        await using var respawnConn = new NpgsqlConnection(MigratorConnectionString);
        await respawnConn.OpenAsync();
        _respawner = await Respawner.CreateAsync(
            respawnConn,
            new RespawnerOptions
            {
                DbAdapter = DbAdapter.Postgres,
                SchemasToInclude = ["public"],
                TablesToIgnore = [new Table("__EFMigrationsHistory")],
            });
    }

    public async Task ResetDatabaseAsync()
    {
        if (_respawner is null)
        {
            return;
        }

        await using var conn = new NpgsqlConnection(MigratorConnectionString);
        await conn.OpenAsync();
        await _respawner.ResetAsync(conn);
    }

    public AppDbContext CreateMigratorDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(MigratorConnectionString)
            .UseSnakeCaseNamingConvention()
            .Options;

        return new AppDbContext(options, new AsyncLocalTenantContext());
    }

    public AppDbContext CreateAppDbContext(
        ITenantContext tenantContext,
        TimeProvider? timeProvider = null,
        IIdempotencyScope? idempotencyScope = null)
    {
        var clock = timeProvider ?? TimeProvider.System;
        var scope = idempotencyScope ?? new IdempotencyScope(PlatformJsonOptions.Default);

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(AppDataSource)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(
                new TenantRlsTransactionInterceptor(tenantContext),
                new TenantWriteEnforcementInterceptor(tenantContext),
                new OutboxSaveChangesInterceptor(tenantContext, clock),
                new AuditSaveChangesInterceptor(tenantContext, clock),
                new IdempotencySaveChangesInterceptor(scope, tenantContext))
            .Options;

        return new AppDbContext(options, tenantContext);
    }

    public async Task DisposeAsync()
    {
        if (AppDataSource is not null)
        {
            await AppDataSource.DisposeAsync();
        }

        await _container.DisposeAsync();
    }

    private static async Task ProvisionRolesAsync(string adminConnectionString)
    {
        await using var conn = new NpgsqlConnection(adminConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText =
            """
            DO $$
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'smk_migrator') THEN
                    CREATE ROLE smk_migrator LOGIN PASSWORD 'smk_migrator_test_pw' CREATEDB BYPASSRLS;
                END IF;
                IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'smk_app') THEN
                    CREATE ROLE smk_app NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE LOGIN PASSWORD 'smk_app_test_pw';
                END IF;
            END $$;
            ALTER SCHEMA public OWNER TO smk_migrator;
            GRANT ALL ON SCHEMA public TO smk_migrator;
            GRANT USAGE ON SCHEMA public TO smk_app;
            """;
        await cmd.ExecuteNonQueryAsync();
    }
}
