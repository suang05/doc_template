using Dapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Identity;
using SmkDoc.Domain.Tenancy;
using SmkDoc.Infrastructure.Caching;
using SmkDoc.Infrastructure.Configuration;
using SmkDoc.Infrastructure.Persistence.Auth;
using SmkDoc.Infrastructure.Persistence.ReadModels;
using SmkDoc.Infrastructure.Security;
using SmkDoc.IntegrationTests.Fixtures;
using Xunit;

namespace SmkDoc.IntegrationTests.Tenancy;

[Collection("PostgresIntegration")]
public sealed class RlsTenantIsolationTests(PostgresIntegrationFixture fixture) : IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task ApiKeys_And_TenantMembers_Should_Be_Strictly_Isolated_Under_ForceRls_As_SmkApp()
    {
        var now = DateTimeOffset.UtcNow;
        var tenantContext = new AsyncLocalTenantContext();
        var crypto = new HmacApiKeyCrypto(Options.Create(new AuthOptions
        {
            JwtSigningKey = new string('k', 40),
            ApiKeyHmacPepper = new string('p', 40),
        }));

        Tenant tenantA;
        Tenant tenantB;
        User userA;
        User userB;

        // 1. Seed 2 tenants + 2 users under Control-Plane scope as smk_app
        using (tenantContext.BeginControlPlaneScope("user:admin@smk.local", ActorType.User, Guid.CreateVersion7()))
        {
            await using var db = fixture.CreateAppDbContext(tenantContext);
            tenantA = Tenant.Create(TenantSlug.Create("tenant-a"), "Tenant A", TenantQuota.Default(), now);
            tenantB = Tenant.Create(TenantSlug.Create("tenant-b"), "Tenant B", TenantQuota.Default(), now);
            userA = User.Create(EmailAddress.Create("a@tenant-a.local"), "$2a$12$aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "Alice", SystemRole.User, now);
            userB = User.Create(EmailAddress.Create("b@tenant-b.local"), "$2a$12$bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", "Bob", SystemRole.User, now);

            db.Tenants.AddRange(tenantA, tenantB);
            db.Users.AddRange(userA, userB);
            await db.SaveChangesAsync();
        }

        // 2. Add memberships & API keys under each tenant's Data-Plane scope
        var keyA = crypto.Generate();
        var keyB = crypto.Generate();

        using (tenantContext.BeginTenantScope(tenantA.Id, "user:a@tenant-a.local", ActorType.User, userA.Id.Value))
        {
            await using var db = fixture.CreateAppDbContext(tenantContext);
            var trackedA = await db.Users.SingleAsync(u => u.Id == userA.Id);
            trackedA.AssignToTenant(tenantA.Id, TenantRole.Admin, now);
            db.ApiKeys.Add(ApiKey.Create(
                new ApiKeyCreationInput
                {
                    TenantId = tenantA.Id,
                    Name = "Key A",
                    KeyPrefix = keyA.KeyPrefix,
                    SecretHmacHash = keyA.SecretHmacHash,
                    Scope = ApiKeyScope.ReadWrite,
                },
                now));
            await db.SaveChangesAsync();
        }

        using (tenantContext.BeginTenantScope(tenantB.Id, "user:b@tenant-b.local", ActorType.User, userB.Id.Value))
        {
            await using var db = fixture.CreateAppDbContext(tenantContext);
            var trackedB = await db.Users.SingleAsync(u => u.Id == userB.Id);
            trackedB.AssignToTenant(tenantB.Id, TenantRole.Admin, now);
            db.ApiKeys.Add(ApiKey.Create(
                new ApiKeyCreationInput
                {
                    TenantId = tenantB.Id,
                    Name = "Key B",
                    KeyPrefix = keyB.KeyPrefix,
                    SecretHmacHash = keyB.SecretHmacHash,
                    Scope = ApiKeyScope.ReadOnly,
                },
                now));
            await db.SaveChangesAsync();
        }

        // 3. Direct query as smk_app WITHOUT app.current_tenant_id MUST fail closed (0 rows)
        await using (var conn = await fixture.AppDataSource.OpenConnectionAsync())
        {
            var apiKeyCount = await conn.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM api_keys;");
            var memberCount = await conn.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM tenant_members;");
            Assert.Equal(0L, apiKeyCount);
            Assert.Equal(0L, memberCount);
        }

        // 4. Scoped query under Tenant A MUST return ONLY Tenant A's rows
        await using (var conn = await fixture.AppDataSource.OpenConnectionAsync())
        await using (var tx = await conn.BeginTransactionAsync())
        {
            await conn.ExecuteAsync(
                "SELECT set_config('app.current_tenant_id', @tid, true);",
                new { tid = tenantA.Id.Value.ToString("D") },
                tx);

            var visibleKeys = (await conn.QueryAsync<string>("SELECT key_prefix FROM api_keys;", transaction: tx)).ToList();
            var visibleMembers = (await conn.QueryAsync<Guid>("SELECT user_id FROM tenant_members;", transaction: tx)).ToList();

            Assert.Single(visibleKeys);
            Assert.Equal(keyA.KeyPrefix, visibleKeys[0]);
            Assert.Single(visibleMembers);
            Assert.Equal(userA.Id.Value, visibleMembers[0]);
        }

        // 5. Verify SECURITY DEFINER bootstrap functions resolve rows as smk_app WITHOUT app.current_tenant_id
        await using var cacheProvider = BuildLocalHybridCacheProvider();
        var authenticator = new PostgresApiKeyAuthenticator(
            cacheProvider.GetRequiredService<HybridCache>(),
            fixture.AppDataSource);
        var membershipReader = new PostgresUserMembershipReader(fixture.AppDataSource);

        var resolvedA = await authenticator.ResolveByPrefixAsync(keyA.KeyPrefix, CancellationToken.None);
        Assert.NotNull(resolvedA);
        Assert.Equal(tenantA.Id.Value, resolvedA.TenantId);
        Assert.Equal("ReadWrite", resolvedA.Scope);

        var roleA = await membershipReader.GetUserTenantRoleAsync(userA.Id.Value, tenantA.Id.Value, CancellationToken.None);
        var roleCross = await membershipReader.GetUserTenantRoleAsync(userA.Id.Value, tenantB.Id.Value, CancellationToken.None);
        Assert.Equal("Admin", roleA);
        Assert.Null(roleCross);

        // 6. Verify Outbox + AuditLogReadModel keyset pagination & RLS isolation
        var auditReadModel = new AuditLogReadModel(fixture.AppDataSource, tenantContext);
        using (tenantContext.BeginTenantScope(tenantA.Id, "user:a@tenant-a.local", ActorType.User, userA.Id.Value))
        {
            var page1 = await auditReadModel.ListCursorAsync(null, null, 1, CancellationToken.None);
            Assert.Single(page1.Items);
            Assert.Equal(tenantA.Id.Value, page1.Items[0].TenantId);
            Assert.True(page1.HasMore);
            Assert.NotNull(page1.NextCursor);

            var page2 = await auditReadModel.ListCursorAsync(null, page1.NextCursor, 10, CancellationToken.None);
            Assert.NotEmpty(page2.Items);
            Assert.All(page2.Items, item => Assert.Equal(tenantA.Id.Value, item.TenantId));
            Assert.DoesNotContain(page2.Items, item => item.Id == page1.Items[0].Id);
        }

        // 7. Verify Outbox persisted domain events
        await using (var migratorDb = fixture.CreateMigratorDbContext())
        {
            var outboxTypes = await migratorDb.OutboxMessages.Select(o => o.EventType).ToListAsync();
            Assert.Contains(outboxTypes, t => t.Contains(nameof(SmkDoc.Domain.Tenancy.Events.TenantCreatedDomainEvent), StringComparison.Ordinal));
        }
    }

    private static ServiceProvider BuildLocalHybridCacheProvider()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Redis:InstanceName"] = "test:" })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPlatformCaching(config);
        return services.BuildServiceProvider();
    }
}
