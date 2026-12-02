using System.Data;
using Dapper;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Tenancy;
using SmkDoc.Infrastructure.Persistence;
using SmkDoc.Infrastructure.Persistence.Entities;
using SmkDoc.Infrastructure.Persistence.Idempotency;
using SmkDoc.Infrastructure.Security;
using SmkDoc.IntegrationTests.Fixtures;
using Xunit;

namespace SmkDoc.IntegrationTests.Persistence;

[Collection("PostgresIntegration")]
public sealed class RlsKernelFoundationTests(PostgresIntegrationFixture fixture) : IAsyncLifetime
{
    private const string SampleFingerprint = "1111111111111111111111111111111111111111111111111111111111111111";

    public Task InitializeAsync() => fixture.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Migrations_HaveZeroPendingModelChanges()
    {
        await using var ctx = fixture.CreateMigratorDbContext();
        Assert.False(ctx.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task TenantWriteEnforcement_BlocksCrossTenantInsertAtOrmLayerBeforeDb()
    {
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();
        var tenantContext = new AsyncLocalTenantContext();

        using (tenantContext.BeginTenantScope(tenantA, "api:keyA", ActorType.ApiKey))
        await using (var ctx = fixture.CreateAppDbContext(tenantContext))
        {
            ctx.IdempotencyRecords.Add(IdempotencyRecord.CreateInProgress(
                tenantB,
                "api:keyA",
                "cross-tenant-key",
                SampleFingerprint,
                TimeProvider.System.GetUtcNow()));

            await Assert.ThrowsAsync<ForbiddenException>(() => new UnitOfWork(ctx).CommitAsync(CancellationToken.None));
        }
    }

    [Fact]
    public async Task IdempotencyRecords_UnderSmkApp_IsolatesTenantsAndWipesSetLocalAfterTransaction()
    {
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();
        var tenantContext = new AsyncLocalTenantContext();
        var store = new PostgresIdempotencyStore(fixture.AppDataSource, tenantContext, TimeProvider.System);

        using (tenantContext.BeginTenantScope(tenantA, "api:keyA", ActorType.ApiKey))
        {
            var lease = await store.TryAcquireOrGetAsync(tenantA, "api:keyA", "k-1", SampleFingerprint, CancellationToken.None);
            Assert.True(lease.Acquired);
        }

        // Raw Dapper as TenantB under smk_app MUST see 0 rows
        await using (var conn = await fixture.AppDataSource.OpenConnectionAsync())
        await using (var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted))
        {
            await conn.ExecuteAsync(
                "SELECT set_config('app.current_tenant_id', @Tid, true), set_config('app.is_control_plane', 'false', true);",
                new { Tid = tenantB.Value.ToString("D") },
                tx);

            var countForB = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM idempotency_records;", transaction: tx);
            Assert.Equal(0, countForB);
            await tx.CommitAsync();
        }

        // EF Core as TenantB inside explicit transaction MUST see 0 rows
        using (tenantContext.BeginTenantScope(tenantB, "api:keyB", ActorType.ApiKey))
        await using (var ctx = fixture.CreateAppDbContext(tenantContext))
        await using (var tx = await ctx.Database.BeginTransactionAsync())
        {
            var countEfB = await ctx.IdempotencyRecords.AsNoTracking().CountAsync();
            Assert.Equal(0, countEfB);
            await tx.CommitAsync();
        }

        // Pooled connection outside any tenant transaction sees 0 rows (SET LOCAL wiped)
        await using (var conn = await fixture.AppDataSource.OpenConnectionAsync())
        {
            var countUnscoped = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM idempotency_records;");
            Assert.Equal(0, countUnscoped);
        }
    }

    [Fact]
    public async Task AuditLogs_UnderSmkApp_EnforcesDualConditionControlPlaneRlsAndImmutability()
    {
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();
        var tenantContext = new AsyncLocalTenantContext();
        var now = TimeProvider.System.GetUtcNow();

        // 1. TenantA writes tenant-scoped audit log
        using (tenantContext.BeginTenantScope(tenantA, "user:alice", ActorType.User))
        await using (var ctx = fixture.CreateAppDbContext(tenantContext))
        {
            ctx.AuditLogs.Add(AuditLog.Create(
                new AuditLogEntry
                {
                    TenantId = tenantA,
                    ActorType = ActorType.User,
                    CallerIdentity = "user:alice",
                    Action = "Template.Added",
                    ResourceType = "Template",
                    ResourceId = "tpl-1",
                },
                now));
            await new UnitOfWork(ctx).CommitAsync(CancellationToken.None);
        }

        // 2. Control-Plane SuperAdmin writes tenant_id IS NULL audit log (MUST SUCCEED)
        using (tenantContext.BeginControlPlaneScope("superadmin:root", ActorType.SuperAdmin))
        await using (var ctx = fixture.CreateAppDbContext(tenantContext))
        {
            ctx.AuditLogs.Add(AuditLog.Create(
                new AuditLogEntry
                {
                    TenantId = null,
                    ActorType = ActorType.SuperAdmin,
                    CallerIdentity = "superadmin:root",
                    Action = "Tenant.Created",
                    ResourceType = "Tenant",
                    ResourceId = tenantA.ToString(),
                },
                now));
            await new UnitOfWork(ctx).CommitAsync(CancellationToken.None);
        }

        // 3. Non-Control-Plane trying to insert tenant_id IS NULL MUST FAIL with PostgreSQL 42501
        using (tenantContext.BeginTenantScope(tenantA, "user:alice", ActorType.User))
        await using (var ctx = fixture.CreateAppDbContext(tenantContext))
        {
            ctx.AuditLogs.Add(AuditLog.Create(
                new AuditLogEntry
                {
                    TenantId = null,
                    ActorType = ActorType.User,
                    CallerIdentity = "user:alice",
                    Action = "FakeControlPlane",
                    ResourceType = "Tenant",
                    ResourceId = "x",
                },
                now));

            var dbEx = await Assert.ThrowsAsync<DbUpdateException>(() => ctx.SaveChangesAsync());
            var pgEx = Assert.IsType<PostgresException>(dbEx.InnerException);
            Assert.Equal("42501", pgEx.SqlState);
        }

        // 4. TenantB sees 0 rows; Control-Plane sees both rows
        using (tenantContext.BeginTenantScope(tenantB, "user:bob", ActorType.User))
        await using (var ctx = fixture.CreateAppDbContext(tenantContext))
        await using (var tx = await ctx.Database.BeginTransactionAsync())
        {
            Assert.Equal(0, await ctx.AuditLogs.AsNoTracking().CountAsync());
            await tx.CommitAsync();
        }

        using (tenantContext.BeginControlPlaneScope("superadmin:root", ActorType.SuperAdmin))
        await using (var ctx = fixture.CreateAppDbContext(tenantContext))
        await using (var tx = await ctx.Database.BeginTransactionAsync())
        {
            Assert.Equal(2, await ctx.AuditLogs.AsNoTracking().CountAsync());
            await tx.CommitAsync();
        }

        // 5. UPDATE and DELETE on audit_logs MUST FAIL with 42501 for smk_app
        await using (var conn = await fixture.AppDataSource.OpenConnectionAsync())
        {
            var updateEx = await Assert.ThrowsAsync<PostgresException>(() =>
                conn.ExecuteAsync("UPDATE audit_logs SET action = 'tampered';"));
            Assert.Equal("42501", updateEx.SqlState);

            var deleteEx = await Assert.ThrowsAsync<PostgresException>(() =>
                conn.ExecuteAsync("DELETE FROM audit_logs;"));
            Assert.Equal("42501", deleteEx.SqlState);
        }
    }
}
