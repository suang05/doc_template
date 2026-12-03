using Npgsql;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Rendering;
using SmkDoc.Domain.Tenancy;
using SmkDoc.Infrastructure.Persistence.ReadModels;
using SmkDoc.Infrastructure.Persistence.Repositories;
using SmkDoc.Infrastructure.Security;
using SmkDoc.IntegrationTests.Fixtures;
using Xunit;

namespace SmkDoc.IntegrationTests.Rendering;

[Collection("PostgresIntegration")]
public sealed class RenderingRlsAndIdempotencyTests(PostgresIntegrationFixture fixture) : IAsyncLifetime
{
    private static readonly DateTimeOffset FixedTime = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    public Task InitializeAsync() => fixture.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Rendering_Tables_Should_Enforce_ForceRls_Across_Tenants_Under_SmkApp()
    {
        var (tenantA, tenantB, templateIdA) = await SeedTwoTenantsWithTemplateAAsync();

        var ctxA = new AsyncLocalTenantContext();
        DocumentId docId;
        DocumentJobId jobId;
        GenerationLogId logId;

        using (ctxA.BeginTenantScope(tenantA, "user:a", ActorType.User))
        {
            await using var dbA = fixture.CreateAppDbContext(ctxA);
            var doc = Document.CreateWithId(
                DocumentId.New(),
                new DocumentCreationInput
                {
                    TenantId = tenantA,
                    DocumentRef = "INV-RLS-001",
                    TemplateId = templateIdA.Value,
                    InitialVersion = new DocumentVersionInput
                    {
                        TemplateVersionNumber = 1,
                        OutputFormat = OutputFormat.Html,
                        StorageKey = $"tenants/{tenantA.Value:D}/documents/2026/12/d.html",
                        FileSizeBytes = 512,
                        Sha256 = Sha256Hash.Create(new string('a', 64)),
                    },
                },
                FixedTime);

            var job = DocumentJob.Create(
                new DocumentJobCreationInput
                {
                    TenantId = tenantA,
                    TemplateId = templateIdA.Value,
                    TemplateVersionNumber = 1,
                    OutputFormat = OutputFormat.Html,
                    BundleAsZip = true,
                    Items = [new DocumentJobItemSpec { ItemIndex = 0, DocumentRef = "B-1", VariablesJson = "{}" }],
                },
                FixedTime);

            var log = GenerationLog.Create(
                new GenerationLogCreationInput
                {
                    Id = GenerationLogId.New(),
                    TenantId = tenantA,
                    DocumentId = doc.Id.Value,
                    TemplateSlug = "invoice",
                    TemplateVersionNumber = 1,
                    Pipeline = ExecutionPipeline.SyncSingle,
                    OutputFormat = OutputFormat.Html,
                    Status = GenerationLogStatus.Succeeded,
                    CallerIdentity = "user:a",
                    PayloadSha256 = Sha256Hash.Create(new string('b', 64)),
                    PayloadSizeBytes = 15,
                    PayloadInlineJson = """{"name":"Test"}""",
                    RenderDurationMs = 42,
                },
                FixedTime);

            new DocumentRepository(dbA).Add(doc);
            new DocumentJobRepository(dbA).Add(job);
            new GenerationLogRepository(dbA).Add(log);
            await dbA.SaveChangesAsync();

            docId = doc.Id;
            jobId = job.Id;
            logId = log.Id;

            IDocumentReadModel docReaderA = new RenderingReadModel(dbA, fixture.AppDataSource, ctxA);
            IDocumentJobReadModel jobReaderA = new RenderingReadModel(dbA, fixture.AppDataSource, ctxA);
            var logReaderA = new RenderingReadModel(dbA, fixture.AppDataSource, ctxA);

            Assert.NotNull(await docReaderA.FindByIdAsync(docId.Value, CancellationToken.None));
            Assert.Single((await docReaderA.ListVersionsAsync(docId.Value, CancellationToken.None))!);
            Assert.NotNull(await jobReaderA.FindByIdAsync(jobId.Value, CancellationToken.None));
            Assert.Single((await jobReaderA.ListAsync(null, 20, null, CancellationToken.None)).Items);
            Assert.Single((await logReaderA.ListAsync(null, 20, null, null, CancellationToken.None)).Items);
            Assert.NotNull(await logReaderA.FindPayloadRecordAsync(logId.Value, CancellationToken.None));
        }

        // Tenant B must see ZERO rows across all 5 rendering tables (404 anti-enumeration)
        var ctxB = new AsyncLocalTenantContext();
        using (ctxB.BeginTenantScope(tenantB, "user:b", ActorType.User))
        {
            await using var dbB = fixture.CreateAppDbContext(ctxB);
            IDocumentReadModel docReaderB = new RenderingReadModel(dbB, fixture.AppDataSource, ctxB);
            IDocumentJobReadModel jobReaderB = new RenderingReadModel(dbB, fixture.AppDataSource, ctxB);
            var logReaderB = new RenderingReadModel(dbB, fixture.AppDataSource, ctxB);

            Assert.Null(await docReaderB.FindByIdAsync(docId.Value, CancellationToken.None));
            Assert.Null(await docReaderB.ListVersionsAsync(docId.Value, CancellationToken.None));
            Assert.Null(await jobReaderB.FindByIdAsync(jobId.Value, CancellationToken.None));
            Assert.Empty((await jobReaderB.ListAsync(null, 20, null, CancellationToken.None)).Items);
            Assert.Empty((await logReaderB.ListAsync(null, 20, null, null, CancellationToken.None)).Items);
            Assert.Null(await logReaderB.FindPayloadRecordAsync(logId.Value, CancellationToken.None));
        }
    }

    [Fact]
    public async Task GenerationLog_Should_Enforce_16KB_CheckConstraint_In_Postgres17()
    {
        var (tenantA, _, _) = await SeedTwoTenantsWithTemplateAAsync();

        await using var conn = await fixture.AppDataSource.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        await using (var setCmd = conn.CreateCommand())
        {
            setCmd.Transaction = tx;
            setCmd.CommandText = "SELECT set_config('app.current_tenant_id', @tid, true);";
            setCmd.Parameters.AddWithValue("@tid", tenantA.Value.ToString("D"));
            await setCmd.ExecuteNonQueryAsync();
        }

        await using var badInsert = conn.CreateCommand();
        badInsert.Transaction = tx;
        badInsert.CommandText =
            """
            INSERT INTO generation_logs
                (id, tenant_id, template_slug, template_version_number, pipeline, output_format, status,
                 caller_identity, payload_sha256hex, payload_size_bytes, payload_inline_json, payload_storage_key,
                 render_duration_ms, created_at)
            VALUES
                (@id, @tid, 'inv', 1, 'SyncSingle', 'Pdf', 'Succeeded',
                 'user:a', @sha, 20000, '{"illegal":"inline"}'::jsonb, NULL, 10, NOW());
            """;
        badInsert.Parameters.AddWithValue("@id", Guid.CreateVersion7());
        badInsert.Parameters.AddWithValue("@tid", tenantA.Value);
        badInsert.Parameters.AddWithValue("@sha", new string('c', 64));

        var pgEx = await Assert.ThrowsAsync<PostgresException>(() => badInsert.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.CheckViolation, pgEx.SqlState);
        Assert.Equal("ck_generation_logs_payload_storage", pgEx.ConstraintName);
    }

    private async Task<(TenantId TenantA, TenantId TenantB, TemplateId TemplateIdA)> SeedTwoTenantsWithTemplateAAsync()
    {
        var tA = Tenant.Create(TenantSlug.Create("rls-render-a"), "Render Tenant A", quota: null, FixedTime);
        var tB = Tenant.Create(TenantSlug.Create("rls-render-b"), "Render Tenant B", quota: null, FixedTime);

        await using var migDb = fixture.CreateMigratorDbContext();
        migDb.Tenants.AddRange(tA, tB);
        await migDb.SaveChangesAsync();

        var tplId = TemplateId.New();
        var tpl = Template.CreateWithId(
            tplId,
            new TemplateCreationInput
            {
                TenantId = tA.Id,
                Slug = TemplateSlug.Create("invoice"),
                Name = "Invoice",
                InitialVersion = new TemplateVersionCreationInput
                {
                    Format = TemplateFormat.Html,
                    StorageKey = $"tenants/{tA.Id.Value:D}/templates/{tplId.Value:D}/v1/template.html",
                    Sha256 = Sha256Hash.Create(new string('1', 64)),
                    VariableSchemaJson = "{}",
                },
            },
            FixedTime);
        tpl.PublishVersion(1, tpl.Version, FixedTime);
        migDb.Templates.Add(tpl);
        await migDb.SaveChangesAsync();

        return (tA.Id, tB.Id, tplId);
    }
}
