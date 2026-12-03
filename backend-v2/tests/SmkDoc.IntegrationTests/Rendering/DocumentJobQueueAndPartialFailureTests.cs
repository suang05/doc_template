using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Application.Features.Rendering.ProcessClaimedDocumentJob;
using SmkDoc.Application.Features.Rendering.RetryDocumentJob;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Rendering;
using SmkDoc.Domain.Tenancy;
using SmkDoc.Infrastructure.Caching;
using SmkDoc.Infrastructure.Messaging;
using SmkDoc.Infrastructure.Persistence;
using SmkDoc.Infrastructure.Persistence.Idempotency;
using SmkDoc.Infrastructure.Persistence.ReadModels;
using SmkDoc.Infrastructure.Persistence.Repositories;
using SmkDoc.Infrastructure.Rendering;
using SmkDoc.Infrastructure.Security;
using SmkDoc.IntegrationTests.Fixtures;
using Xunit;
using ZiggyCreatures.Caching.Fusion;

namespace SmkDoc.IntegrationTests.Rendering;

[Collection("PostgresIntegration")]
public sealed class DocumentJobQueueAndPartialFailureTests(PostgresIntegrationFixture fixture) : IAsyncLifetime
{
    private static readonly DateTimeOffset FixedTime = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    public Task InitializeAsync() => fixture.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task FnClaimNextDocumentJob_Should_Prevent_DoubleClaim_And_Reclaim_Expired_Lease()
    {
        var (tenantId, templateId, _) = await SeedTenantAndTemplateAsync();

        var ctx = new AsyncLocalTenantContext();
        Guid jobId;
        using (ctx.BeginTenantScope(tenantId, "user:batch", ActorType.User))
        {
            await using var db = fixture.CreateAppDbContext(ctx);
            var job = DocumentJob.Create(
                new DocumentJobCreationInput
                {
                    TenantId = tenantId,
                    TemplateId = templateId.Value,
                    TemplateVersionNumber = 1,
                    OutputFormat = OutputFormat.Html,
                    BundleAsZip = true,
                    Items = [new DocumentJobItemSpec { ItemIndex = 0, DocumentRef = "R-1", VariablesJson = "{}" }],
                },
                FixedTime);
            new DocumentJobRepository(db).Add(job);
            await db.SaveChangesAsync();
            jobId = job.Id.Value;
        }

        // Two concurrent workers race to claim the single queued job (SKIP LOCKED -> strictly 1 wins)
        var q1 = new PostgresDocumentJobQueue(fixture.AppDataSource, new AsyncLocalTenantContext());
        var q2 = new PostgresDocumentJobQueue(fixture.AppDataSource, new AsyncLocalTenantContext());

        var claims = await Task.WhenAll(
            q1.TryClaimNextAsync("worker-1", TimeSpan.FromSeconds(60), CancellationToken.None),
            q2.TryClaimNextAsync("worker-2", TimeSpan.FromSeconds(60), CancellationToken.None));

        var winners = claims.Where(c => c is not null).ToList();
        Assert.Single(winners);
        Assert.Equal(jobId, winners[0]!.JobId);
        Assert.Equal(tenantId.Value, winners[0]!.TenantId);

        // Expire lease in DB and verify another worker reclaims cleanly
        await using (var migConn = new Npgsql.NpgsqlConnection(fixture.MigratorConnectionString))
        {
            await migConn.OpenAsync();
            await using var expireCmd = migConn.CreateCommand();
            expireCmd.CommandText = "UPDATE document_jobs SET lease_expires_at = NOW() - interval '10 seconds' WHERE id = @id;";
            expireCmd.Parameters.AddWithValue("@id", jobId);
            await expireCmd.ExecuteNonQueryAsync();
        }

        var reclaimed = await q2.TryClaimNextAsync("worker-recovery", TimeSpan.FromSeconds(60), CancellationToken.None);
        Assert.NotNull(reclaimed);
        Assert.Equal(jobId, reclaimed!.JobId);
    }

    [Fact]
    public async Task ProcessClaimedDocumentJob_With_TwoValid_And_OneInvalid_Should_Produce_PartiallySucceeded_Zip_Manifest_And_Retry_Failed_Only()
    {
        var (tenantId, templateId, templateKey) = await SeedTenantAndTemplateAsync();
        var storage = new InMemoryStoragePort();
        await storage.UploadAsync(
            templateKey,
            new MemoryStream(Encoding.UTF8.GetBytes("<h1>{{ customer.name }} ({{ customer.taxId }})</h1>")),
            "text/html",
            CancellationToken.None);

        var ctx = new AsyncLocalTenantContext();
        Guid jobId;
        using (ctx.BeginTenantScope(tenantId, "user:batch", ActorType.User))
        {
            await using var db = fixture.CreateAppDbContext(ctx);
            var job = DocumentJob.Create(
                new DocumentJobCreationInput
                {
                    TenantId = tenantId,
                    TemplateId = templateId.Value,
                    TemplateVersionNumber = 1,
                    OutputFormat = OutputFormat.Html,
                    BundleAsZip = true,
                    Items =
                    [
                        new DocumentJobItemSpec { ItemIndex = 0, DocumentRef = "RPT-001", VariablesJson = """{"customer":{"name":"Alpha","taxId":"0105550001"}}""" },
                        new DocumentJobItemSpec { ItemIndex = 1, DocumentRef = "RPT-002", VariablesJson = """{"customer":{"name":"MissingTax"}}""" },
                        new DocumentJobItemSpec { ItemIndex = 2, DocumentRef = "RPT-003", VariablesJson = """{"customer":{"name":"Gamma","taxId":"0105550003"}}""" },
                    ],
                },
                FixedTime);
            new DocumentJobRepository(db).Add(job);
            await db.SaveChangesAsync();
            jobId = job.Id.Value;
        }

        var queue = new PostgresDocumentJobQueue(fixture.AppDataSource, ctx);
        var claimed = await queue.TryClaimNextAsync("worker-e2e", TimeSpan.FromSeconds(60), CancellationToken.None);
        Assert.NotNull(claimed);
        Assert.Equal(jobId, claimed!.JobId);

        var services = new ServiceCollection();
        services.AddFusionCache().AsHybridCache();
        using var sp = services.BuildServiceProvider();
        var hybridCache = sp.GetRequiredService<HybridCache>();
        var fakeClock = new FakeTimeProvider(FixedTime.AddSeconds(10));

        using (ctx.BeginTenantScope(tenantId, "worker:e2e", ActorType.System))
        {
            await using var db = fixture.CreateAppDbContext(ctx, fakeClock);
            var templateReader = new CachedPublishedTemplateReader(db, hybridCache);
            var fontReader = new CachedFontCatalogReader(db, hybridCache);
            var tenantReadModel = new TenantReadModel(db);
            var policy = new RenderingPolicy(ctx, templateReader, tenantReadModel, new IdempotencyScope(PlatformJsonOptions.Default), fakeClock);
            var dataBinding = new DataBindingEngine(Substitute.For<IDatasetExecutionPort>(), hybridCache);
            var engineFactory = new RenderEngineFactory([new HtmlRenderEngine()]);
            var synthesizer = new DocumentSynthesizer(dataBinding, engineFactory, Substitute.For<IPdfRenderer>(), storage, fontReader);
            var batchProcessor = new BatchJobProcessor(policy, new DocumentRepository(db), new GenerationLogRepository(db), synthesizer);

            var handler = new ProcessClaimedDocumentJobCommandHandler(
                policy,
                new DocumentJobRepository(db),
                queue,
                batchProcessor,
                new UnitOfWork(db));

            await handler.Handle(new ProcessClaimedDocumentJobCommand(jobId, "worker-e2e", TimeSpan.FromSeconds(60)), CancellationToken.None);

            // Verify PartiallySucceeded state + archive.zip containing canonical manifest.json
            IDocumentJobReadModel readModel = new RenderingReadModel(db, fixture.AppDataSource, ctx);
            var detail = await readModel.FindByIdAsync(jobId, CancellationToken.None);
            Assert.NotNull(detail);
            Assert.Equal("PartiallySucceeded", detail!.Status);
            Assert.Equal(2, detail.SucceededCount);
            Assert.Equal(1, detail.FailedCount);
            Assert.True(detail.HasArchive);

            var archiveKey = await readModel.FindArchiveStorageKeyAsync(jobId, CancellationToken.None);
            Assert.NotNull(archiveKey);
            await using var zipStream = await storage.DownloadAsync(archiveKey!, CancellationToken.None);
            using var zip = new ZipArchive(zipStream, ZipArchiveMode.Read);
            Assert.NotNull(zip.GetEntry("RPT-001.html"));
            Assert.NotNull(zip.GetEntry("RPT-003.html"));
            Assert.Null(zip.GetEntry("RPT-002.html"));

            var manifestEntry = zip.GetEntry("manifest.json");
            Assert.NotNull(manifestEntry);
            await using var manifestStream = await manifestEntry!.OpenAsync(CancellationToken.None);
            using var manifestReader = new StreamReader(manifestStream, Encoding.UTF8);
            var manifest = JsonSerializer.Deserialize<BatchManifestDocument>(await manifestReader.ReadToEndAsync(), PlatformJsonOptions.Default);
            Assert.NotNull(manifest);
            Assert.Equal("PartiallySucceeded", manifest!.Status);
            Assert.Equal(2, manifest.SucceededCount);
            Assert.Equal(1, manifest.FailedCount);
            Assert.Single(manifest.FailedItems);
            Assert.Equal(ErrorCodes.SchemaValidationFailed, manifest.FailedItems[0].ErrorCode);

            // Verify Outbox captured DocumentJobCompletedDomainEvent atomically
            var outboxClaim = new PostgresOutboxClaimStore(fixture.AppDataSource);
            var outboxEvents = await outboxClaim.ClaimDueBatchAsync(10, CancellationToken.None);
            Assert.Contains(outboxEvents, e => e.EventType == nameof(DocumentJobCompletedDomainEvent));

            // Verify :retry re-queues strictly the 1 failed item
            var retryHandler = new RetryDocumentJobCommandHandler(
                new DocumentJobRepository(db), queue, new UnitOfWork(db), fakeClock);
            var retried = await retryHandler.Handle(new RetryDocumentJobCommand(jobId), CancellationToken.None);
            Assert.Equal("Queued", retried.Status);
            Assert.Equal(2, retried.SucceededCount);
            Assert.Equal(0, retried.FailedCount);

            var afterRetry = await readModel.FindByIdAsync(jobId, CancellationToken.None);
            Assert.Equal("Succeeded", afterRetry!.Items.Single(i => i.ItemIndex == 0).Status);
            Assert.Equal("Pending", afterRetry.Items.Single(i => i.ItemIndex == 1).Status);
            Assert.Equal("Succeeded", afterRetry.Items.Single(i => i.ItemIndex == 2).Status);
        }
    }

    private async Task<(TenantId TenantId, TemplateId TemplateId, string TemplateKey)> SeedTenantAndTemplateAsync()
    {
        var tenant = Tenant.Create(TenantSlug.Create("batch-tenant"), "Batch Tenant", quota: null, FixedTime);
        await using var migDb = fixture.CreateMigratorDbContext();
        migDb.Tenants.Add(tenant);
        await migDb.SaveChangesAsync();

        var tplId = TemplateId.New();
        var key = $"tenants/{tenant.Id.Value:D}/templates/{tplId.Value:D}/v1/template.html";
        const string schema =
            """
            {
              "$schema": "https://json-schema.org/draft/2020-12/schema",
              "type": "object",
              "required": ["customer"],
              "properties": {
                "customer": {
                  "type": "object",
                  "required": ["name", "taxId"],
                  "properties": {
                    "name": { "type": "string" },
                    "taxId": { "type": "string" }
                  }
                }
              }
            }
            """;

        var tpl = Template.CreateWithId(
            tplId,
            new TemplateCreationInput
            {
                TenantId = tenant.Id,
                Slug = TemplateSlug.Create("batch-invoice"),
                Name = "Batch Invoice",
                InitialVersion = new TemplateVersionCreationInput
                {
                    Format = TemplateFormat.Html,
                    StorageKey = key,
                    Sha256 = Sha256Hash.Create(new string('2', 64)),
                    VariableSchemaJson = schema,
                },
            },
            FixedTime);
        tpl.PublishVersion(1, tpl.Version, FixedTime);
        migDb.Templates.Add(tpl);
        await migDb.SaveChangesAsync();

        return (tenant.Id, tplId, key);
    }

    private sealed class InMemoryStoragePort : IStoragePort
    {
        private readonly ConcurrentDictionary<string, byte[]> _objects = new(StringComparer.Ordinal);

        public async Task UploadAsync(string objectKey, Stream content, string contentType, CancellationToken ct)
        {
            if (content.CanSeek)
            {
                content.Position = 0;
            }

            await using var ms = new MemoryStream();
            await content.CopyToAsync(ms, ct);
            _objects[objectKey] = ms.ToArray();
        }

        public Task<Stream> DownloadAsync(string objectKey, CancellationToken ct) =>
            Task.FromResult<Stream>(new MemoryStream(_objects[objectKey]));

        public Task DeleteAsync(string objectKey, CancellationToken ct)
        {
            _objects.TryRemove(objectKey, out _);
            return Task.CompletedTask;
        }

        public Task<bool> ExistsAsync(string objectKey, CancellationToken ct) =>
            Task.FromResult(_objects.ContainsKey(objectKey));
    }
}
