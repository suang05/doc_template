using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SmkDoc.Application.Features.Identity.AddTenantUser;
using SmkDoc.Application.Features.Identity.CreateApiKey;
using SmkDoc.Application.Features.Identity.GetTenantUserById;
using SmkDoc.Application.Features.Identity.ListApiKeys;
using SmkDoc.Application.Features.Identity.ListTenantUsers;
using SmkDoc.Application.Features.Identity.RemoveTenantUser;
using SmkDoc.Application.Features.Identity.RevokeApiKey;
using SmkDoc.Application.Features.Tenancy.ActivateTenant;
using SmkDoc.Application.Features.Tenancy.CreateTenant;
using SmkDoc.Application.Features.Tenancy.SuspendTenant;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Identity.Events;
using SmkDoc.Infrastructure.Caching;
using SmkDoc.Infrastructure.Configuration;
using SmkDoc.Infrastructure.Persistence;
using SmkDoc.Infrastructure.Persistence.Auth;
using SmkDoc.Infrastructure.Persistence.ReadModels;
using SmkDoc.Infrastructure.Persistence.Repositories;
using SmkDoc.Infrastructure.Security;
using SmkDoc.IntegrationTests.Fixtures;
using Xunit;

namespace SmkDoc.IntegrationTests.Tenancy;

[Collection("PostgresIntegration")]
public sealed class TenancyAndIdentitySlicesIntegrationTests(PostgresIntegrationFixture fixture) : IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Tenant_Lifecycle_Handlers_Should_Audit_SuperAdmin_And_Invalidate_TierA_Status_Cache()
    {
        await using var cacheProvider = BuildLocalHybridCacheProvider();
        var statusReader = new CachedTenantStatusReader(
            cacheProvider.GetRequiredService<HybridCache>(),
            fixture.AppDataSource);

        var tenantContext = new AsyncLocalTenantContext();
        var adminUserId = Guid.CreateVersion7();

        Guid tenantId;
        using (tenantContext.BeginSuperAdminControlPlaneScope("user:root@smk.local", adminUserId))
        {
            await using var db = fixture.CreateAppDbContext(tenantContext);
            var createHandler = new CreateTenantCommandHandler(new TenantRepository(db), new UnitOfWork(db), TimeProvider.System);
            var created = await createHandler.Handle(new CreateTenantCommand { Slug = "acme-ops", Name = "Acme Ops" }, CancellationToken.None);
            tenantId = created.Id;
            Assert.Equal("Active", created.Status);
            Assert.Equal(1L, created.Version);
        }

        // Warm Tier A tenant status cache
        Assert.Equal("Active", await statusReader.GetStatusAsync(tenantId, CancellationToken.None));

        // Suspend -> MUST invalidate Tier A cache immediately and record ActorType.SuperAdmin audit row
        using (tenantContext.BeginSuperAdminControlPlaneScope("user:root@smk.local", adminUserId))
        {
            await using var db = fixture.CreateAppDbContext(tenantContext);
            var suspendHandler = new SuspendTenantCommandHandler(
                new TenantRepository(db),
                statusReader,
                new UnitOfWork(db),
                TimeProvider.System);
            var suspended = await suspendHandler.Handle(new SuspendTenantCommand(tenantId), CancellationToken.None);
            Assert.Equal("Suspended", suspended.Status);
        }

        Assert.Equal("Suspended", await statusReader.GetStatusAsync(tenantId, CancellationToken.None));

        // Activate -> MUST invalidate Tier A cache immediately back to Active
        using (tenantContext.BeginSuperAdminControlPlaneScope("user:root@smk.local", adminUserId))
        {
            await using var db = fixture.CreateAppDbContext(tenantContext);
            var activateHandler = new ActivateTenantCommandHandler(
                new TenantRepository(db),
                statusReader,
                new UnitOfWork(db),
                TimeProvider.System);
            var activated = await activateHandler.Handle(new ActivateTenantCommand(tenantId), CancellationToken.None);
            Assert.Equal("Active", activated.Status);
        }

        Assert.Equal("Active", await statusReader.GetStatusAsync(tenantId, CancellationToken.None));

        await using var verifyDb = fixture.CreateMigratorDbContext();
        var superAdminAudits = await verifyDb.AuditLogs
            .IgnoreQueryFilters()
            .Where(a => a.ActorId == adminUserId && a.ActorType == ActorType.SuperAdmin)
            .ToListAsync();
        Assert.Equal(3, superAdminAudits.Count);
        Assert.All(superAdminAudits, a => Assert.Null(a.TenantId));
    }

    [Fact]
    public async Task TenantUsers_And_ApiKeys_Handlers_Should_Execute_EndToEnd_Under_ForceRls_As_SmkApp()
    {
        await using var cacheProvider = BuildLocalHybridCacheProvider();
        var authenticator = new PostgresApiKeyAuthenticator(
            cacheProvider.GetRequiredService<HybridCache>(),
            fixture.AppDataSource);
        var crypto = new HmacApiKeyCrypto(Options.Create(new AuthOptions
        {
            JwtSigningKey = new string('k', 40),
            ApiKeyHmacPepper = new string('p', 40),
        }));
        var hasher = new BcryptPasswordHasher();

        var tenantContext = new AsyncLocalTenantContext();
        var superAdminId = Guid.CreateVersion7();

        Guid tenantId;
        using (tenantContext.BeginSuperAdminControlPlaneScope("user:root@smk.local", superAdminId))
        {
            await using var db = fixture.CreateAppDbContext(tenantContext);
            var createTenant = new CreateTenantCommandHandler(new TenantRepository(db), new UnitOfWork(db), TimeProvider.System);
            var created = await createTenant.Handle(new CreateTenantCommand { Slug = "gamma-corp", Name = "Gamma Corp" }, CancellationToken.None);
            tenantId = created.Id;
        }

        // 1. Add, Get, List, Role-Update, and Remove tenant user under SuperAdmin Data-Plane scope
        Guid memberUserId;
        using (tenantContext.BeginSuperAdminTenantScope(tenantId, "user:root@smk.local", superAdminId))
        {
            await using (var db = fixture.CreateAppDbContext(tenantContext))
            {
                var addHandler = new AddTenantUserCommandHandler(
                    tenantContext,
                    new UserRepository(db),
                    hasher,
                    new UnitOfWork(db),
                    TimeProvider.System);

                var added = await addHandler.Handle(
                    new AddTenantUserCommand
                    {
                        Email = "author@gamma.local",
                        DisplayName = "Gamma Author",
                        TenantRole = "Author",
                        InitialPassword = "GammaPassword123!",
                    },
                    CancellationToken.None);
                memberUserId = added.UserId;
                Assert.Equal("Author", added.TenantRole);
            }

            await using (var db = fixture.CreateAppDbContext(tenantContext))
            {
                var readModel = new IdentityReadModel(db);
                var fetched = await new GetTenantUserByIdQueryHandler(readModel)
                    .Handle(new GetTenantUserByIdQuery(memberUserId), CancellationToken.None);
                Assert.Equal("author@gamma.local", fetched.Email);

                var list = await new ListTenantUsersQueryHandler(readModel)
                    .Handle(new ListTenantUsersQuery(1, 20, "Gamma"), CancellationToken.None);
                Assert.Single(list.Items);
            }

            // Promote existing member from Author -> Admin
            await using (var db = fixture.CreateAppDbContext(tenantContext))
            {
                var promoteHandler = new AddTenantUserCommandHandler(
                    tenantContext,
                    new UserRepository(db),
                    hasher,
                    new UnitOfWork(db),
                    TimeProvider.System);

                var promoted = await promoteHandler.Handle(
                    new AddTenantUserCommand { Email = "author@gamma.local", TenantRole = "Admin" },
                    CancellationToken.None);
                Assert.Equal("Admin", promoted.TenantRole);
            }

            // Remove member and verify 404
            await using (var db = fixture.CreateAppDbContext(tenantContext))
            {
                var removeHandler = new RemoveTenantUserCommandHandler(
                    tenantContext,
                    new UserRepository(db),
                    new UnitOfWork(db),
                    TimeProvider.System);
                await removeHandler.Handle(new RemoveTenantUserCommand(memberUserId), CancellationToken.None);
            }

            await using (var db = fixture.CreateAppDbContext(tenantContext))
            {
                var getHandler = new GetTenantUserByIdQueryHandler(new IdentityReadModel(db));
                await Assert.ThrowsAsync<NotFoundException>(() =>
                    getHandler.Handle(new GetTenantUserByIdQuery(memberUserId), CancellationToken.None));
            }

            // 2. Create, List, Warm Tier A Cache, and Revoke API Key
            Guid keyId;
            string keyPrefix;
            await using (var db = fixture.CreateAppDbContext(tenantContext))
            {
                var createKey = new CreateApiKeyCommandHandler(
                    tenantContext,
                    new ApiKeyRepository(db),
                    crypto,
                    new UnitOfWork(db),
                    TimeProvider.System);

                var createdKey = await createKey.Handle(
                    new CreateApiKeyCommand { Name = "CI Pipeline Key", Scope = "ReadWrite" },
                    CancellationToken.None);
                keyId = createdKey.Id;
                keyPrefix = createdKey.KeyPrefix;
                Assert.Equal(1L, createdKey.Version);
                Assert.StartsWith("smk_live_", createdKey.PlainTextKey, StringComparison.Ordinal);
            }

            await using (var db = fixture.CreateAppDbContext(tenantContext))
            {
                var listed = await new ListApiKeysQueryHandler(new IdentityReadModel(db))
                    .Handle(new ListApiKeysQuery(1, 20), CancellationToken.None);
                var summary = Assert.Single(listed.Items);
                Assert.Equal(1L, summary.Version);
            }

            var cachedActive = await authenticator.ResolveByPrefixAsync(keyPrefix, CancellationToken.None);
            Assert.NotNull(cachedActive);
            Assert.Null(cachedActive.RevokedAt);

            await using (var db = fixture.CreateAppDbContext(tenantContext))
            {
                var revokeKey = new RevokeApiKeyCommandHandler(
                    new ApiKeyRepository(db),
                    authenticator,
                    new UnitOfWork(db),
                    TimeProvider.System);
                await revokeKey.Handle(new RevokeApiKeyCommand(keyId), CancellationToken.None);
            }

            // Tier A cache MUST reflect revocation immediately
            var afterRevoke = await authenticator.ResolveByPrefixAsync(keyPrefix, CancellationToken.None);
            Assert.NotNull(afterRevoke);
            Assert.NotNull(afterRevoke.RevokedAt);
        }

        // Verify Outbox persisted ApiKeyRevokedDomainEvent and AuditLogs recorded SuperAdmin Data-Plane mutations
        await using var verifyDb = fixture.CreateMigratorDbContext();
        var outboxTypes = await verifyDb.OutboxMessages.Select(o => o.EventType).ToListAsync();
        Assert.Contains(outboxTypes, t => t.Contains(nameof(ApiKeyRevokedDomainEvent), StringComparison.Ordinal));

        var targetTenantId = (TenantId)tenantId;
        var dataPlaneSuperAdminAudits = await verifyDb.AuditLogs
            .IgnoreQueryFilters()
            .Where(a => a.TenantId == targetTenantId && a.ActorType == ActorType.SuperAdmin)
            .ToListAsync();
        Assert.NotEmpty(dataPlaneSuperAdminAudits);
    }

    [Fact]
    public async Task Deactivated_User_Should_Fail_CachedUserStatusReader_And_FnListUserMemberships_Immediately()
    {
        await using var cacheProvider = BuildLocalHybridCacheProvider();
        var userStatusReader = new CachedUserStatusReader(
            cacheProvider.GetRequiredService<HybridCache>(),
            fixture.AppDataSource);
        var membershipReader = new PostgresUserMembershipReader(fixture.AppDataSource);
        var hasher = new BcryptPasswordHasher();

        var tenantContext = new AsyncLocalTenantContext();
        var rootId = Guid.CreateVersion7();

        Guid tenantId;
        Guid userId;
        using (tenantContext.BeginSuperAdminControlPlaneScope("user:root@smk.local", rootId))
        {
            await using var db = fixture.CreateAppDbContext(tenantContext);
            var createdTenant = await new CreateTenantCommandHandler(new TenantRepository(db), new UnitOfWork(db), TimeProvider.System)
                .Handle(new CreateTenantCommand { Slug = "revocation-test", Name = "Revocation Test" }, CancellationToken.None);
            tenantId = createdTenant.Id;
        }

        using (tenantContext.BeginSuperAdminTenantScope(tenantId, "user:root@smk.local", rootId))
        {
            await using var db = fixture.CreateAppDbContext(tenantContext);
            var added = await new AddTenantUserCommandHandler(
                tenantContext,
                new UserRepository(db),
                hasher,
                new UnitOfWork(db),
                TimeProvider.System).Handle(
                new AddTenantUserCommand
                {
                    Email = "staff@revocation.local",
                    DisplayName = "Staff Member",
                    TenantRole = "Author",
                    InitialPassword = "StaffPassword123!",
                },
                CancellationToken.None);
            userId = added.UserId;
        }

        // Warm Tier A cache & verify active membership
        var beforeStatus = await userStatusReader.GetStatusAsync(userId, CancellationToken.None);
        Assert.NotNull(beforeStatus);
        Assert.True(beforeStatus.IsActive);
        Assert.Equal("Author", await membershipReader.GetUserTenantRoleAsync(userId, tenantId, CancellationToken.None));

        // Deactivate user in DB and invalidate Tier A user status cache
        using (tenantContext.BeginSuperAdminControlPlaneScope("user:root@smk.local", rootId))
        {
            await using var db = fixture.CreateAppDbContext(tenantContext);
            var user = await db.Users.SingleAsync(u => u.Id == (Domain.Identity.UserId)userId);
            user.Deactivate(TimeProvider.System.GetUtcNow());
            await new UnitOfWork(db).CommitAsync(CancellationToken.None);
            await userStatusReader.InvalidateAsync(userId, CancellationToken.None);
        }

        // Tier A user status MUST reflect inactive immediately AND fn_list_user_memberships MUST return null
        var afterStatus = await userStatusReader.GetStatusAsync(userId, CancellationToken.None);
        Assert.NotNull(afterStatus);
        Assert.False(afterStatus.IsActive);
        Assert.Null(await membershipReader.GetUserTenantRoleAsync(userId, tenantId, CancellationToken.None));
    }

    private static ServiceProvider BuildLocalHybridCacheProvider()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Redis:InstanceName"] = "test-slices:" })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPlatformCaching(config);
        return services.BuildServiceProvider();
    }
}
