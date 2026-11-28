using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmkDoc.Domain.Entities;
using SmkDoc.Domain.Enums;
using SmkDoc.Domain.ValueObjects;
using SmkDoc.Infrastructure.Contexts;
using SmkDoc.Infrastructure.Persistence.Repositories;
using SmkDoc.IntegrationTests.Fixtures;

namespace SmkDoc.IntegrationTests.Persistence;

[Trait("Category", "Integration")]
[Collection(PostgresIntegrationSuiteDefinition.Name)]
public sealed class TemplateCircularInsertIntegrationTests(PostgreSqlContainerFixture fixture)
{
    [RequiresPostgreSqlFact]
    public async Task UnitOfWorkCommitAsync_WhenCreatingTemplateWithPublishedInitialVersion_PersistsAtomicallyUnderRls()
    {
        var pair = await PostgresIntegrationTestSupport.SeedTwoProjectsAsync(fixture, "TplCycle");
        var now = new DateTimeOffset(2026, 11, 20, 5, 30, 0, TimeSpan.Zero);

        await using var appDs = new NpgsqlDataSourceBuilder(fixture.AppRoleConnectionString).Build();
        var ctx = new CurrentProjectContext();
        ctx.SetProject(pair.ProjectA.Id, "tpl-creator");

        Guid createdTemplateId;
        Guid initialVersionId;

        await using (var db = PostgresIntegrationTestSupport.CreateDbContext(appDs, ctx))
        {
            var repo = new TemplateRepository(db);
            var uow = new UnitOfWork(db);

            var template = Template.Create(
                pair.ProjectA.Id,
                TemplateName.Create("Cycle Safe Template"),
                TemplateSlug.Create("cycle-safe-template"),
                "contract",
                now);

            var version = template.CreateNextVersion(
                $"templates/{pair.ProjectA.Id.Value}/v1.html",
                TemplateFormat.Html,
                "tpl-creator",
                now,
                "Initial version");

            var mapping = FieldMapping.Create(
                template.Id,
                "customerName",
                "customer.name",
                "Customer Name",
                required: true,
                sortOrder: 0,
                now: now,
                dataSourceType: DataSourceType.Json);
            template.AddFieldMapping(mapping, now);

            await repo.AddAsync(template, CancellationToken.None);
            await uow.CommitAsync(CancellationToken.None);

            createdTemplateId = template.Id.Value;
            initialVersionId = version.Id;

            template.CurrentVersionId.Should().Be(initialVersionId);
            template.CurrentVersion.Should().NotBeNull();
            template.CurrentVersion!.Id.Should().Be(initialVersionId);
        }

        // Verify persisted state cleanly in a fresh DbContext under smk_app RLS
        var readCtx = new CurrentProjectContext();
        readCtx.SetProject(pair.ProjectA.Id, "tpl-reader");
        await using (var readDb = PostgresIntegrationTestSupport.CreateDbContext(appDs, readCtx))
        {
            var readRepo = new TemplateRepository(readDb);
            var loaded = await readRepo.GetByIdWithDetailsAsync(new Domain.ValueObjects.Ids.TemplateId(createdTemplateId), CancellationToken.None);
            loaded.Should().NotBeNull();
            loaded!.CurrentVersionId.Should().Be(initialVersionId);
            loaded.CurrentVersion.Should().NotBeNull();
            loaded.CurrentVersion!.Version.Should().Be(1);
            loaded.Versions.Should().ContainSingle(v => v.Id == initialVersionId && v.Status == TemplateVersionStatus.Published);
            loaded.FieldMappings.Should().ContainSingle(m => m.Placeholder == "customerName");

            var outboxTypes = await readDb.OutboxMessages
                .AsNoTracking()
                .Where(m => m.ProjectId == pair.ProjectA.Id.Value)
                .Select(m => m.EventType)
                .ToListAsync();
            outboxTypes.Should().Contain("template.created.v1");
            outboxTypes.Should().Contain("template.published.v1");
        }
    }
}
