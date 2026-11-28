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
public sealed class GenerationLogMetricsIntegrationTests(PostgreSqlContainerFixture fixture)
{
    [RequiresPostgreSqlFact]
    public async Task GetMetricsAsync_OnEmptyAndPopulatedLogs_TranslatesTopAppsAggregationUnderPostgresRls()
    {
        var pair = await PostgresIntegrationTestSupport.SeedTwoProjectsAsync(fixture, "LogMetrics");
        var now = new DateTimeOffset(2026, 11, 20, 5, 0, 0, TimeSpan.Zero);

        await using var appDs = new NpgsqlDataSourceBuilder(fixture.AppRoleConnectionString).Build();

        // 1. Empty table baseline
        var emptyCtx = new CurrentProjectContext();
        emptyCtx.SetProject(pair.ProjectA.Id, "metrics-empty");
        await using (var db = PostgresIntegrationTestSupport.CreateDbContext(appDs, emptyCtx))
        {
            var repo = new GenerationLogMetricsRepository(db);
            var emptyMetrics = await repo.GetMetricsAsync(null, null, CancellationToken.None);
            emptyMetrics.TotalGenerations.Should().Be(0);
            emptyMetrics.SuccessfulGenerations.Should().Be(0);
            emptyMetrics.FailedGenerations.Should().Be(0);
            emptyMetrics.AverageDurationMs.Should().Be(0d);
            emptyMetrics.TotalFileSizeBytes.Should().Be(0L);
            emptyMetrics.TopCallerApps.Should().BeEmpty();
        }

        // 2. Insert logs for Project A and Project B across distinct CallerApp values
        await using (var adminDs = new NpgsqlDataSourceBuilder(fixture.ConnectionString).Build())
        {
            var seedCtxA = new CurrentProjectContext();
            seedCtxA.SetProject(pair.ProjectA.Id, "seed-a");
            await using var seedDbA = PostgresIntegrationTestSupport.CreateDbContext(adminDs, seedCtxA);
            seedDbA.GenerationLogs.AddRange(
                GenerationLog.Create(
                    pair.ProjectA.Id,
                    new GenerationTarget(outputFormat: OutputFormat.Pdf, outputKey: "a/1.pdf"),
                    new GenerationContext(CallerApp: "crm-api", TriggerSource: "api"),
                    GenerationMetrics.Of(100, 1024, 1),
                    GenerationStatus.Success,
                    now.AddMinutes(-5)),
                GenerationLog.Create(
                    pair.ProjectA.Id,
                    new GenerationTarget(outputFormat: OutputFormat.Pdf, outputKey: "a/2.pdf"),
                    new GenerationContext(CallerApp: "crm-api", TriggerSource: "api"),
                    GenerationMetrics.Of(200, 2048, 2),
                    GenerationStatus.Success,
                    now.AddMinutes(-3)),
                GenerationLog.CreateFailure(
                    pair.ProjectA.Id,
                    new GenerationTarget(outputFormat: OutputFormat.Pdf),
                    new GenerationContext(CallerApp: "portal-ui", TriggerSource: "portal"),
                    300,
                    "Timeout",
                    now.AddMinutes(-1)));
            await seedDbA.SaveChangesAsync();

            var seedCtxB = new CurrentProjectContext();
            seedCtxB.SetProject(pair.ProjectB.Id, "seed-b");
            await using var seedDbB = PostgresIntegrationTestSupport.CreateDbContext(adminDs, seedCtxB);
            seedDbB.GenerationLogs.Add(
                GenerationLog.Create(
                    pair.ProjectB.Id,
                    new GenerationTarget(outputFormat: OutputFormat.Pdf, outputKey: "b/1.pdf"),
                    new GenerationContext(CallerApp: "other-tenant-app", TriggerSource: "api"),
                    GenerationMetrics.Of(500, 4096, 1),
                    GenerationStatus.Success,
                    now));
            await seedDbB.SaveChangesAsync();
        }

        // 3. Query Project A metrics under smk_app RLS — translates GroupBy + OrderByDescending natively
        var readCtxA = new CurrentProjectContext();
        readCtxA.SetProject(pair.ProjectA.Id, "metrics-read");
        await using (var readDbA = PostgresIntegrationTestSupport.CreateDbContext(appDs, readCtxA))
        {
            var repo = new GenerationLogMetricsRepository(readDbA);
            var metrics = await repo.GetMetricsAsync(null, null, CancellationToken.None);

            metrics.TotalGenerations.Should().Be(3);
            metrics.SuccessfulGenerations.Should().Be(2);
            metrics.FailedGenerations.Should().Be(1);
            metrics.AverageDurationMs.Should().Be(200d);
            metrics.TotalFileSizeBytes.Should().Be(3072L);
            metrics.TopCallerApps.Should().HaveCount(2);
            metrics.TopCallerApps.Select(x => (x.CallerApp, x.GenerationCount)).Should().ContainInOrder(
                ("crm-api", 2),
                ("portal-ui", 1));
        }
    }
}
