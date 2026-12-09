using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Integration;
using SmkDoc.Domain.Tenancy;
using SmkDoc.Infrastructure.Persistence;
using SmkDoc.Infrastructure.Persistence.Repositories;
using SmkDoc.Infrastructure.Security;
using SmkDoc.IntegrationTests.Fixtures;
using Xunit;

namespace SmkDoc.IntegrationTests.Authoring;

[Collection("PostgresIntegration")]
public sealed class OptimisticConcurrencyTests(PostgresIntegrationFixture fixture) : IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Template_Publish_V1_Then_V2_Then_Rollback_To_V1_Should_Succeed_Without_Unique_Violation()
    {
        var now = DateTimeOffset.UtcNow;
        var tenantContext = new AsyncLocalTenantContext();
        var tenant = await SeedTenantAsync(tenantContext, "rollback-tenant", now);

        Guid templateId;
        using (tenantContext.BeginTenantScope(tenant.Id, "user:author@rollback.local", ActorType.User, Guid.CreateVersion7()))
        {
            await using var db = fixture.CreateAppDbContext(tenantContext);
            var repo = new TemplateRepository(db);
            var uow = new UnitOfWork(db);

            var entity = Template.CreateWithId(
                TemplateId.New(),
                new TemplateCreationInput
                {
                    TenantId = tenant.Id,
                    Slug = TemplateSlug.Create("sales-invoice"),
                    Name = "Sales Invoice",
                    InitialVersion = new TemplateVersionCreationInput
                    {
                        Format = TemplateFormat.Html,
                        StorageKey = $"tenants/{tenant.Id.Value}/templates/t/v1.html",
                        Sha256 = Sha256Hash.Create(new string('a', 64)),
                        VariableSchemaJson = """{"type":"object"}""",
                    },
                },
                now);

            repo.Add(entity);
            await uow.CommitAsync(CancellationToken.None);
            templateId = entity.Id.Value;

            // Publish v1 (version 1 -> 2)
            var loaded1 = await repo.FindByIdWithVersionsAsync((TemplateId)templateId, CancellationToken.None);
            Assert.NotNull(loaded1);
            loaded1!.PublishVersion(1, expectedVersion: 1, now.AddMinutes(1));
            await uow.CommitAsync(CancellationToken.None);

            // Add v2 Draft (version 2 -> 3)
            var loaded2 = await repo.FindByIdWithVersionsAsync((TemplateId)templateId, CancellationToken.None);
            loaded2!.AddDraftVersion(
                new TemplateVersionCreationInput
                {
                    Format = TemplateFormat.Html,
                    StorageKey = $"tenants/{tenant.Id.Value}/templates/t/v2.html",
                    Sha256 = Sha256Hash.Create(new string('b', 64)),
                    VariableSchemaJson = """{"type":"object"}""",
                },
                now.AddMinutes(2));
            await uow.CommitAsync(CancellationToken.None);

            // Publish v2 (archives v1, publishes v2; version 3 -> 4)
            var loaded3 = await repo.FindByIdWithVersionsAsync((TemplateId)templateId, CancellationToken.None);
            loaded3!.PublishVersion(2, expectedVersion: 3, now.AddMinutes(3));
            await uow.CommitAsync(CancellationToken.None);

            // Rollback to v1 (archives v2, re-publishes v1; version 4 -> 5 — zero 23505!)
            var loaded4 = await repo.FindByIdWithVersionsAsync((TemplateId)templateId, CancellationToken.None);
            loaded4!.RollbackToVersion(1, expectedVersion: 4, now.AddMinutes(4));
            await uow.CommitAsync(CancellationToken.None);
        }

        // Verify persisted DB state in a fresh DbContext
        using (tenantContext.BeginTenantScope(tenant.Id, "user:author@rollback.local", ActorType.User, Guid.CreateVersion7()))
        {
            await using var verifyDb = fixture.CreateAppDbContext(tenantContext);
            var repo = new TemplateRepository(verifyDb);
            var final = await repo.FindByIdWithVersionsAsync((TemplateId)templateId, CancellationToken.None);

            Assert.NotNull(final);
            Assert.Equal(5, final!.Version);
            Assert.Equal(1, final.PublishedVersionNumber);
            Assert.Equal(TemplateVersionStatus.Published, final.Versions.Single(v => v.VersionNumber == 1).Status);
            Assert.Equal(TemplateVersionStatus.Archived, final.Versions.Single(v => v.VersionNumber == 2).Status);
        }
    }

    [Fact]
    public async Task Stale_ExpectedVersion_Should_Throw_PreconditionFailed_On_Template_DataConnection_And_Dataset()
    {
        var now = DateTimeOffset.UtcNow;
        var tenantContext = new AsyncLocalTenantContext();
        var tenant = await SeedTenantAsync(tenantContext, "concurrency-tenant", now);

        using (tenantContext.BeginTenantScope(tenant.Id, "user:admin@concurrency.local", ActorType.User, Guid.CreateVersion7()))
        {
            await using var db = fixture.CreateAppDbContext(tenantContext);
            var templateRepo = new TemplateRepository(db);
            var connRepo = new DataConnectionRepository(db);
            var dsRepo = new DatasetRepository(db);
            var uow = new UnitOfWork(db);

            var tpl = Template.CreateWithId(
                TemplateId.New(),
                new TemplateCreationInput
                {
                    TenantId = tenant.Id,
                    Slug = TemplateSlug.Create("occ-tpl"),
                    Name = "OCC Template",
                    InitialVersion = new TemplateVersionCreationInput
                    {
                        Format = TemplateFormat.Html,
                        StorageKey = "k/v1.html",
                        Sha256 = Sha256Hash.Create(new string('1', 64)),
                        VariableSchemaJson = "{}",
                    },
                },
                now);
            var conn = DataConnection.Create(tenant.Id, "Primary PG", DatabaseProvider.PostgreSql, "v1:encrypted", now);
            var ds = Dataset.Create(
                new DatasetCreationInput
                {
                    TenantId = tenant.Id,
                    DataConnectionId = conn.Id,
                    Alias = DatasetAlias.Create("sales"),
                    Name = "Sales",
                    SqlQueryTemplate = "SELECT 1",
                    ParameterSchemaJson = "{}",
                    CacheTtlSeconds = 60,
                },
                now);

            templateRepo.Add(tpl);
            connRepo.Add(conn);
            dsRepo.Add(ds);
            await uow.CommitAsync(CancellationToken.None);

            // Bump all three to version 2
            tpl.Update(new TemplateUpdateInput { Name = "OCC Template v2", ExpectedVersion = 1 }, now.AddSeconds(1));
            conn.Update(new DataConnectionUpdateInput { Name = "Primary PG v2", Provider = DatabaseProvider.PostgreSql, ExpectedVersion = 1 }, now.AddSeconds(1));
            ds.Update(new DatasetUpdateInput
            {
                DataConnectionId = conn.Id,
                Name = "Sales v2",
                SqlQueryTemplate = "SELECT 2",
                ParameterSchemaJson = "{}",
                CacheTtlSeconds = 30,
                ExpectedVersion = 1,
            }, now.AddSeconds(1));
            await uow.CommitAsync(CancellationToken.None);

            // Attempt stale version 1 update on all three -> 412 PRECONDITION_FAILED
            var tplEx = Assert.Throws<ConcurrencyVersionMismatchException>(() =>
                tpl.Update(new TemplateUpdateInput { Name = "Stale", ExpectedVersion = 1 }, now.AddSeconds(2)));
            var connEx = Assert.Throws<ConcurrencyVersionMismatchException>(() =>
                conn.Update(new DataConnectionUpdateInput { Name = "Stale", Provider = DatabaseProvider.PostgreSql, ExpectedVersion = 1 }, now.AddSeconds(2)));
            var dsEx = Assert.Throws<ConcurrencyVersionMismatchException>(() =>
                ds.Update(new DatasetUpdateInput
                {
                    DataConnectionId = conn.Id,
                    Name = "Stale",
                    SqlQueryTemplate = "SELECT 3",
                    ParameterSchemaJson = "{}",
                    CacheTtlSeconds = 0,
                    ExpectedVersion = 1,
                }, now.AddSeconds(2)));

            Assert.Equal(ErrorCodes.PreconditionFailed, tplEx.ErrorCode);
            Assert.Equal(ErrorCodes.PreconditionFailed, connEx.ErrorCode);
            Assert.Equal(ErrorCodes.PreconditionFailed, dsEx.ErrorCode);
        }
    }

    private async Task<Tenant> SeedTenantAsync(AsyncLocalTenantContext tenantContext, string slug, DateTimeOffset now)
    {
        using (tenantContext.BeginControlPlaneScope("user:super@smk.local", ActorType.SuperAdmin, Guid.CreateVersion7()))
        {
            await using var db = fixture.CreateAppDbContext(tenantContext);
            var tenant = Tenant.Create(TenantSlug.Create(slug), slug, TenantQuota.Default(), now);
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
            return tenant;
        }
    }
}
