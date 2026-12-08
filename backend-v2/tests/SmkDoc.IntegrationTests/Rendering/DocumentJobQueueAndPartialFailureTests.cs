using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using NSubstitute;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Application.Features.Rendering.CancelDocumentJob;
using SmkDoc.Application.Features.Rendering.DownloadDocumentJobArchive;
using SmkDoc.Application.Features.Rendering.ProcessClaimedDocumentJob;
using SmkDoc.Application.Features.Rendering.RetryDocumentJob;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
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

        var q1 = new PostgresDocumentJobQueue(fixture.AppDataSource, new AsyncLocalTenantContext());
        var q2 = new PostgresDocumentJobQueue(fixture.AppDataSource, new AsyncLocalTenantContext());

        var claims = await Task.WhenAll(
            q1.TryClaimNextAsync("worker-1", TimeSpan.FromSeconds(60), CancellationToken.None),
            q2.TryClaimNextAsync("worker-2", TimeSpan.FromSeconds(60), CancellationToken.None));

        var winners = claims.Where(c => c is not null).ToList();
        Assert.Single(winners);
        Assert.Equal(jobId, winners[0]!.JobId);
        Assert.Equal(tenantId.Value, winners[0]!.TenantId);

        await using (var migConn = new NpgsqlConnection(fixture.MigratorConnectionString))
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
    public async Task ProcessClaimedDocumentJob_Should_Preserve_Run1_Files_In_Archive_After_Retry_Run2()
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

        // Run #1: 2 succeeded, 1 failed -> PartiallySucceeded + Failed GenerationLog recorded
        using (ctx.BeginTenantScope(tenantId, "worker:e2e", ActorType.System))
        {
            await using var db = fixture.CreateAppDbContext(ctx, fakeClock);
            await using var harness = CreateProcessHandler(db, ctx, queue, hybridCache, storage, fakeClock);
            await harness.Handler.Handle(new ProcessClaimedDocumentJobCommand(jobId, "worker-e2e", TimeSpan.FromSeconds(60)), CancellationToken.None);

            var readModel = new RenderingReadModel(db, fixture.AppDataSource, ctx);
            IDocumentJobReadModel jobReadModel = readModel;
            var detail = await jobReadModel.FindByIdAsync(jobId, CancellationToken.None);
            Assert.Equal("PartiallySucceeded", detail!.Status);
            Assert.Equal(2, detail.SucceededCount);
            Assert.Equal(1, detail.FailedCount);

            var failedLogs = await readModel.ListAsync(null, 20, "batch-invoice", "Failed", CancellationToken.None);
            Assert.Single(failedLogs.Items);
            Assert.Equal(ErrorCodes.SchemaValidationFailed, failedLogs.Items[0].ErrorCode);

            var outboxEvents = await new PostgresOutboxClaimStore(fixture.AppDataSource).ClaimDueBatchAsync(10, CancellationToken.None);
            Assert.Contains(outboxEvents, e => e.EventType == nameof(DocumentJobCompletedDomainEvent));

            // Trigger :retry -> strictly failed item #1 resets to Pending, archive keys cleared & download blocked (409)
            var retryHandler = new RetryDocumentJobCommandHandler(new DocumentJobRepository(db), queue, new UnitOfWork(db), fakeClock);
            var retried = await retryHandler.Handle(new RetryDocumentJobCommand(jobId), CancellationToken.None);
            Assert.Equal("Queued", retried.Status);
            Assert.Equal(2, retried.SucceededCount);
            Assert.Equal(0, retried.FailedCount);
            Assert.Null(await jobReadModel.FindArchiveStorageKeyAsync(jobId, CancellationToken.None));

            var downloadHandler = new DownloadDocumentJobArchiveQueryHandler(jobReadModel, storage);
            await Assert.ThrowsAsync<ConflictException>(() =>
                downloadHandler.Handle(new DownloadDocumentJobArchiveQuery(jobId), CancellationToken.None));
        }

        // Fix item #1 payload, re-claim, and run Worker Run #2 -> archive.zip MUST contain ALL 3 files (RPT-001, RPT-002, RPT-003)
        await using (var migConn = new NpgsqlConnection(fixture.MigratorConnectionString))
        {
            await migConn.OpenAsync();
            await using var fixCmd = migConn.CreateCommand();
            fixCmd.CommandText =
                """
                UPDATE document_job_items
                SET variables_json = '{"customer":{"name":"BetaFixed","taxId":"0105550002"}}'::jsonb
                WHERE document_job_id = @jobId AND item_index = 1;
                UPDATE document_jobs SET next_available_at = NOW() - interval '1 second' WHERE id = @jobId;
                """;
            fixCmd.Parameters.AddWithValue("@jobId", jobId);
            await fixCmd.ExecuteNonQueryAsync();
        }

        var claimedRun2 = await queue.TryClaimNextAsync("worker-e2e-run2", TimeSpan.FromSeconds(60), CancellationToken.None);
        Assert.NotNull(claimedRun2);
        Assert.Equal(jobId, claimedRun2!.JobId);

        fakeClock.Advance(TimeSpan.FromSeconds(30));
        using (ctx.BeginTenantScope(tenantId, "worker:e2e-run2", ActorType.System))
        {
            await using var db = fixture.CreateAppDbContext(ctx, fakeClock);
            await using var harness = CreateProcessHandler(db, ctx, queue, hybridCache, storage, fakeClock);
            await harness.Handler.Handle(new ProcessClaimedDocumentJobCommand(jobId, "worker-e2e-run2", TimeSpan.FromSeconds(60)), CancellationToken.None);

            IDocumentJobReadModel jobReadModel = new RenderingReadModel(db, fixture.AppDataSource, ctx);
            var finalDetail = await jobReadModel.FindByIdAsync(jobId, CancellationToken.None);
            Assert.Equal("Succeeded", finalDetail!.Status);
            Assert.Equal(3, finalDetail.SucceededCount);
            Assert.Equal(0, finalDetail.FailedCount);

            var archiveKey = await jobReadModel.FindArchiveStorageKeyAsync(jobId, CancellationToken.None);
            await using var zipStream = await storage.DownloadAsync(archiveKey!, CancellationToken.None);
            using var zip = new ZipArchive(zipStream, ZipArchiveMode.Read);
            Assert.NotNull(zip.GetEntry("0000_RPT-001.html"));
            Assert.NotNull(zip.GetEntry("0001_RPT-002.html"));
            Assert.NotNull(zip.GetEntry("0002_RPT-003.html"));

            var manifestEntry = zip.GetEntry("manifest.json");
            await using var manifestStream = await manifestEntry!.OpenAsync(CancellationToken.None);
            using var manifestReader = new StreamReader(manifestStream, Encoding.UTF8);
            var manifest = JsonSerializer.Deserialize<BatchManifestDocument>(await manifestReader.ReadToEndAsync(), PlatformJsonOptions.Default);
            Assert.Equal("Succeeded", manifest!.Status);
            Assert.Equal(3, manifest.SucceededItems.Count);
            Assert.Empty(manifest.FailedItems);
        }
    }

    [Fact]
    public async Task RunningJob_Cancel_Signal_Should_Close_Cleanly_As_Canceled_Without_412_Concurrency_Conflict()
    {
        var (tenantId, templateId, templateKey) = await SeedTenantAndTemplateAsync();
        var storage = new InMemoryStoragePort();
        await storage.UploadAsync(
            templateKey,
            new MemoryStream(Encoding.UTF8.GetBytes("<h1>{{ customer.name }}</h1>")),
            "text/html",
            CancellationToken.None);

        var ctx = new AsyncLocalTenantContext();
        Guid jobId;
        using (ctx.BeginTenantScope(tenantId, "user:cancel", ActorType.User))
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
                    Items = [new DocumentJobItemSpec { ItemIndex = 0, DocumentRef = "C-1", VariablesJson = """{"customer":{"name":"A","taxId":"1"}}""" }],
                },
                FixedTime);
            new DocumentJobRepository(db).Add(job);
            await db.SaveChangesAsync();
            jobId = job.Id.Value;
        }

        var queue = new PostgresDocumentJobQueue(fixture.AppDataSource, ctx);
        var claimed = await queue.TryClaimNextAsync("worker-cancel", TimeSpan.FromSeconds(60), CancellationToken.None);
        Assert.NotNull(claimed);

        // User sends POST :cancel while job is Running
        using (ctx.BeginTenantScope(tenantId, "user:cancel", ActorType.User))
        {
            await using var db = fixture.CreateAppDbContext(ctx);
            var cancelHandler = new CancelDocumentJobCommandHandler(
                new DocumentJobRepository(db), queue, new UnitOfWork(db), new FakeTimeProvider(FixedTime));
            var status = await cancelHandler.Handle(new CancelDocumentJobCommand(jobId), CancellationToken.None);
            Assert.True(status.CancelRequested);
        }

        // Worker detects cancel_requested and closes cleanly as Canceled with zero 412 version conflict
        var services = new ServiceCollection();
        services.AddFusionCache().AsHybridCache();
        using var sp = services.BuildServiceProvider();
        using (ctx.BeginTenantScope(tenantId, "worker:cancel", ActorType.System))
        {
            await using var db = fixture.CreateAppDbContext(ctx);
            await using var harness = CreateProcessHandler(db, ctx, queue, sp.GetRequiredService<HybridCache>(), storage, new FakeTimeProvider(FixedTime.AddSeconds(5)));
            await harness.Handler.Handle(new ProcessClaimedDocumentJobCommand(jobId, "worker-cancel", TimeSpan.FromSeconds(60)), CancellationToken.None);

            IDocumentJobReadModel readModel = new RenderingReadModel(db, fixture.AppDataSource, ctx);
            var detail = await readModel.FindByIdAsync(jobId, CancellationToken.None);
            Assert.Equal("Canceled", detail!.Status);
            Assert.True(detail.CancelRequested);
        }
    }

    [Fact]
    public async Task RetentionPurgeStore_Should_Purge_Expired_Documents_Jobs_Logs_And_Idempotency_With_Storage_Cleanup()
    {
        var (tenantId, templateId, _) = await SeedTenantAndTemplateAsync();
        var storage = new InMemoryStoragePort();
        var oldTime = FixedTime.AddDays(-45);

        var docKey = $"tenants/{tenantId.Value:D}/documents/2026/10/old.html";
        var archiveKey = $"tenants/{tenantId.Value:D}/jobs/old/archive.zip";
        var manifestKey = $"tenants/{tenantId.Value:D}/jobs/old/manifest.json";
        var auditKey = $"tenants/{tenantId.Value:D}/audit-payloads/2026/10/old.json.gz";
        foreach (var k in new[] { docKey, archiveKey, manifestKey, auditKey })
        {
            await storage.UploadAsync(k, new MemoryStream("old"u8.ToArray()), "application/octet-stream", CancellationToken.None);
        }

        var ctx = new AsyncLocalTenantContext();
        using (ctx.BeginTenantScope(tenantId, "user:ret", ActorType.User))
        {
            await using var db = fixture.CreateAppDbContext(ctx, new FakeTimeProvider(oldTime));
            var doc = Document.CreateWithId(
                DocumentId.New(),
                new DocumentCreationInput
                {
                    TenantId = tenantId,
                    DocumentRef = "OLD-DOC-1",
                    TemplateId = templateId.Value,
                    InitialVersion = new DocumentVersionInput
                    {
                        TemplateVersionNumber = 1,
                        OutputFormat = OutputFormat.Html,
                        StorageKey = docKey,
                        FileSizeBytes = 10,
                        Sha256 = Sha256Hash.Create(new string('a', 64)),
                    },
                },
                oldTime);

            var job = DocumentJob.Create(
                new DocumentJobCreationInput
                {
                    TenantId = tenantId,
                    TemplateId = templateId.Value,
                    TemplateVersionNumber = 1,
                    OutputFormat = OutputFormat.Html,
                    BundleAsZip = true,
                    Items = [new DocumentJobItemSpec { ItemIndex = 0, DocumentRef = "OLD-J-1", VariablesJson = "{}" }],
                },
                oldTime);
            job.RecordItemSucceeded(0, doc.Id.Value, 10, oldTime);
            job.Complete(archiveKey, manifestKey, oldTime);

            var log = GenerationLog.Create(
                new GenerationLogCreationInput
                {
                    Id = GenerationLogId.New(),
                    TenantId = tenantId,
                    DocumentId = doc.Id.Value,
                    TemplateSlug = "batch-invoice",
                    TemplateVersionNumber = 1,
                    Pipeline = ExecutionPipeline.SyncSingle,
                    OutputFormat = OutputFormat.Html,
                    Status = GenerationLogStatus.Succeeded,
                    CallerIdentity = "user:ret",
                    PayloadSha256 = Sha256Hash.Create(new string('b', 64)),
                    PayloadSizeBytes = 20_000,
                    PayloadStorageKey = auditKey,
                    RenderDurationMs = 10,
                },
                oldTime);

            new DocumentRepository(db).Add(doc);
            new DocumentJobRepository(db).Add(job);
            new GenerationLogRepository(db).Add(log);
            await db.SaveChangesAsync();
        }

        var purgeStore = new PostgresRetentionPurgeStore(fixture.AppDataSource, storage, NullLogger<PostgresRetentionPurgeStore>.Instance);
        var purged = await purgeStore.PurgeTenantExpiredRecordsAsync(tenantId.Value, 30, FixedTime, CancellationToken.None);

        Assert.Equal(3, purged); // 1 log + 1 document (+version cascade) + 1 job (+item cascade)
        Assert.False(await storage.ExistsAsync(docKey, CancellationToken.None));
        Assert.False(await storage.ExistsAsync(archiveKey, CancellationToken.None));
        Assert.False(await storage.ExistsAsync(manifestKey, CancellationToken.None));
        Assert.False(await storage.ExistsAsync(auditKey, CancellationToken.None));
    }

    [Fact]
    public async Task ProcessClaimedDocumentJob_ItemCommitConflict_Should_IsolateChangeTracker_CleanupMinioOrphan_And_ContinueNextItem()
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
        using (ctx.BeginTenantScope(tenantId, "user:conflict", ActorType.User))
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
                        new DocumentJobItemSpec { ItemIndex = 0, DocumentRef = "CONFLICT-001", VariablesJson = """{"customer":{"name":"Race","taxId":"111"}}""" },
                        new DocumentJobItemSpec { ItemIndex = 1, DocumentRef = "CLEAN-002", VariablesJson = """{"customer":{"name":"Clean","taxId":"222"}}""" },
                    ],
                },
                FixedTime);
            new DocumentJobRepository(db).Add(job);
            await db.SaveChangesAsync();
            jobId = job.Id.Value;
        }

        var queue = new PostgresDocumentJobQueue(fixture.AppDataSource, ctx);
        var claimed = await queue.TryClaimNextAsync("worker-iso", TimeSpan.FromSeconds(60), CancellationToken.None);
        Assert.NotNull(claimed);

        var services = new ServiceCollection();
        services.AddFusionCache().AsHybridCache();
        using var sp = services.BuildServiceProvider();
        var hybridCache = sp.GetRequiredService<HybridCache>();
        var fakeClock = new FakeTimeProvider(FixedTime.AddSeconds(15));

        var itemCommitCount = 0;
        using (ctx.BeginTenantScope(tenantId, "worker:iso", ActorType.System))
        {
            await using var db = fixture.CreateAppDbContext(ctx, fakeClock);
            await using var harness = CreateProcessHandler(
                db,
                ctx,
                queue,
                hybridCache,
                storage,
                fakeClock,
                itemUnitOfWorkFactory: itemDb => new FailFirstCommitUnitOfWork(
                    new UnitOfWork(itemDb),
                    () => Interlocked.Increment(ref itemCommitCount) == 1
                        ? ConflictException.DuplicateDocumentRef("CONFLICT-001")
                        : null));

            await harness.Handler.Handle(
                new ProcessClaimedDocumentJobCommand(jobId, "worker-iso", TimeSpan.FromSeconds(60)),
                CancellationToken.None);

            var readModel = new RenderingReadModel(db, fixture.AppDataSource, ctx);
            IDocumentJobReadModel jobReadModel = readModel;
            var detail = await jobReadModel.FindByIdAsync(jobId, CancellationToken.None);
            Assert.NotNull(detail);
            Assert.Equal("PartiallySucceeded", detail!.Status);
            Assert.Equal(1, detail.SucceededCount);
            Assert.Equal(1, detail.FailedCount);

            // Verify MinIO orphan from item #0 was deleted: only item #1's rendered document remains under documents/
            var documentKeys = storage.Keys.Where(k => k.Contains("/documents/", StringComparison.Ordinal)).ToList();
            Assert.Single(documentKeys);

            // Verify both failed log (item #0) and succeeded log (item #1) were committed cleanly
            var failedLogs = await readModel.ListAsync(null, 20, "batch-invoice", "Failed", CancellationToken.None);
            Assert.Single(failedLogs.Items);
            Assert.Equal(ErrorCodes.DuplicateDocumentRef, failedLogs.Items[0].ErrorCode);

            var succeededLogs = await readModel.ListAsync(null, 20, "batch-invoice", "Succeeded", CancellationToken.None);
            Assert.Single(succeededLogs.Items);

            // Verify archive.zip contains CLEAN-002 cleanly
            var archiveKey = await jobReadModel.FindArchiveStorageKeyAsync(jobId, CancellationToken.None);
            await using var zipStream = await storage.DownloadAsync(archiveKey!, CancellationToken.None);
            using var zip = new ZipArchive(zipStream, ZipArchiveMode.Read);
            Assert.Null(zip.GetEntry("0000_CONFLICT-001.html"));
            Assert.NotNull(zip.GetEntry("0001_CLEAN-002.html"));
        }
    }

    private BatchHandlerHarness CreateProcessHandler(
        AppDbContext db,
        AsyncLocalTenantContext ctx,
        PostgresDocumentJobQueue queue,
        HybridCache hybridCache,
        InMemoryStoragePort storage,
        FakeTimeProvider fakeClock,
        Func<AppDbContext, IUnitOfWork>? itemUnitOfWorkFactory = null)
    {
        var itemServices = new ServiceCollection();
        itemServices.AddScoped<AsyncLocalTenantContext>();
        itemServices.AddScoped<ITenantContext>(sp => sp.GetRequiredService<AsyncLocalTenantContext>());
        itemServices.AddScoped<ITenantScope>(sp => sp.GetRequiredService<AsyncLocalTenantContext>());
        itemServices.AddScoped(sp => fixture.CreateAppDbContext(sp.GetRequiredService<AsyncLocalTenantContext>(), fakeClock));
        itemServices.AddScoped<IDocumentRepository>(sp => new DocumentRepository(sp.GetRequiredService<AppDbContext>()));
        itemServices.AddScoped<IGenerationLogRepository>(sp => new GenerationLogRepository(sp.GetRequiredService<AppDbContext>()));
        itemServices.AddScoped(sp =>
        {
            var itemDb = sp.GetRequiredService<AppDbContext>();
            return itemUnitOfWorkFactory is not null ? itemUnitOfWorkFactory(itemDb) : new UnitOfWork(itemDb);
        });
        itemServices.AddScoped<IRenderingPolicy>(sp => new RenderingPolicy(
            sp.GetRequiredService<ITenantContext>(),
            new CachedPublishedTemplateReader(sp.GetRequiredService<AppDbContext>(), hybridCache),
            new TenantReadModel(sp.GetRequiredService<AppDbContext>()),
            new IdempotencyScope(PlatformJsonOptions.Default),
            fakeClock));
        itemServices.AddScoped<IDocumentSynthesizer>(sp => new DocumentSynthesizer(
            new DataBindingEngine(Substitute.For<IDatasetExecutionPort>(), hybridCache),
            new RenderEngineFactory([new HtmlRenderEngine()]),
            Substitute.For<IPdfRenderer>(),
            storage,
            new CachedFontCatalogReader(sp.GetRequiredService<AppDbContext>(), hybridCache)));

        var itemProvider = itemServices.BuildServiceProvider();

        var policy = new RenderingPolicy(
            ctx,
            new CachedPublishedTemplateReader(db, hybridCache),
            new TenantReadModel(db),
            new IdempotencyScope(PlatformJsonOptions.Default),
            fakeClock);
        var synthesizer = new DocumentSynthesizer(
            new DataBindingEngine(Substitute.For<IDatasetExecutionPort>(), hybridCache),
            new RenderEngineFactory([new HtmlRenderEngine()]),
            Substitute.For<IPdfRenderer>(),
            storage,
            new CachedFontCatalogReader(db, hybridCache));
        var batchProcessor = new ScopedBatchJobProcessor(
            itemProvider.GetRequiredService<IServiceScopeFactory>(),
            ctx,
            new RenderingReadModel(db, fixture.AppDataSource, ctx),
            synthesizer);

        var handler = new ProcessClaimedDocumentJobCommandHandler(
            policy, new DocumentJobRepository(db), queue, batchProcessor, new UnitOfWork(db));
        return new BatchHandlerHarness(handler, itemProvider);
    }

    private sealed class BatchHandlerHarness(
        ProcessClaimedDocumentJobCommandHandler handler,
        ServiceProvider provider) : IAsyncDisposable
    {
        public ProcessClaimedDocumentJobCommandHandler Handler { get; } = handler;

        public ValueTask DisposeAsync() => provider.DisposeAsync();
    }

    private sealed class FailFirstCommitUnitOfWork(
        IUnitOfWork inner,
        Func<Exception?> failureFactory) : IUnitOfWork
    {
        public Task<int> CommitAsync(CancellationToken ct = default)
        {
            var failure = failureFactory();
            if (failure is not null)
            {
                return Task.FromException<int>(failure);
            }

            return inner.CommitAsync(ct);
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

        public IReadOnlyCollection<string> Keys => [.. _objects.Keys];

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
