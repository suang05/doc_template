using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Identity;
using SmkDoc.Infrastructure.Persistence;
using SmkDoc.Infrastructure.Persistence.Interceptors;
using SmkDoc.Infrastructure.Security;
using SmkDoc.IntegrationTests.Fixtures;
using SmkDoc.Migrator;
using Xunit;

namespace SmkDoc.IntegrationTests.Migrator;

[Collection("PostgresIntegration")]
public sealed class SuperAdminBootstrapTests(PostgresIntegrationFixture fixture) : IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task SeedIfEmptyAsync_Should_Be_Idempotent_Use_Bcrypt12_And_Write_System_AuditLog()
    {
        var hasher = new BcryptPasswordHasher();
        var options = new BootstrapOptions
        {
            AdminEmail = "superadmin@smk.local",
            AdminPassword = "BootstrapPassword123!",
            AdminDisplayName = "Initial SuperAdmin",
        };

        var tenantContext = new AsyncLocalTenantContext();
        var dbOptions = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(fixture.MigratorConnectionString)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(
                new TenantRlsTransactionInterceptor(tenantContext),
                new AuditSaveChangesInterceptor(tenantContext, TimeProvider.System))
            .Options;

        await using (var db = new AppDbContext(dbOptions, tenantContext))
        {
            var runner = new SuperAdminBootstrapRunner(
                db,
                tenantContext,
                hasher,
                TimeProvider.System,
                NullLogger<SuperAdminBootstrapRunner>.Instance);

            await runner.SeedIfEmptyAsync(options, CancellationToken.None);
            await runner.SeedIfEmptyAsync(options, CancellationToken.None);
        }

        await using (var verifyDb = fixture.CreateMigratorDbContext())
        {
            var users = await verifyDb.Users.ToListAsync();
            Assert.Single(users);
            Assert.Equal("superadmin@smk.local", users[0].Email.Value);
            Assert.Equal(SystemRole.SuperAdmin, users[0].SystemRole);
            Assert.Contains("$12$", users[0].PasswordHash, StringComparison.Ordinal);
            Assert.True(hasher.Verify("BootstrapPassword123!", users[0].PasswordHash));

            var audit = await verifyDb.AuditLogs
                .IgnoreQueryFilters()
                .SingleAsync(a => a.CallerIdentity == "system:bootstrap" && a.ResourceType == nameof(User));
            Assert.Null(audit.TenantId);
            Assert.Equal(ActorType.System, audit.ActorType);
            Assert.Equal(users[0].Id.Value.ToString("D"), audit.ResourceId);
        }
    }
}
