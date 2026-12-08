using System.Collections.Concurrent;
using System.Text;
using MediatR;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using NSubstitute;
using SmkDoc.Application.Common.Behaviors;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Application.Features.Rendering.GenerateDocument;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Authoring.Events;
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
public sealed class RenderingRlsAndIdempotencyTests(PostgresIntegrationFixture fixture) : IAsyncLifetime
{
    private static readonly DateTimeOffset FixedTime = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    public Task InitializeAsync() => fixture.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Rendering_Tables_Should_Enforce_ForceRls_Across_Tenants_Under_SmkApp()
    {
        var (tenantA, tenantB, templateIdA, _) = await SeedTwoTenantsWithTemplateAAsync();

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
        var (tenantA, _, _, _) = await SeedTwoTenantsWithTemplateAAsync();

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
                 caller_identity, payload_sha256_hex, payload_size_bytes, payload_inline_json, payload_storage_key,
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

    [Fact]
    public async Task PipelineA_GenerateDocument_Should_Enforce_Idempotency_Revisioning_And_Record_Failed_AuditLog()
    {
        var (tenantA, _, _, templateKey) = await SeedTwoTenantsWithTemplateAAsync();
        var storage = new TestInMemoryStoragePort();
        await storage.UploadAsync(
            templateKey,
            new MemoryStream(Encoding.UTF8.GetBytes("<h1>{{ customer.name }}</h1>")),
            "text/html",
            CancellationToken.None);

        var services = new ServiceCollection();
        services.AddFusionCache().AsHybridCache();
        using var sp = services.BuildServiceProvider();
        var hybridCache = sp.GetRequiredService<HybridCache>();
        var fakeClock = new FakeTimeProvider(FixedTime.AddMinutes(1));
        var ctx = new AsyncLocalTenantContext();

        async Task<GenerateDocumentDto> RunGenerateAsync(GenerateDocumentCommand cmd)
        {
            using (ctx.BeginTenantScope(tenantA, "user:pipe-a", ActorType.User))
            {
                var idempotencyScope = new IdempotencyScope(PlatformJsonOptions.Default);
                await using var db = fixture.CreateAppDbContext(ctx, fakeClock, idempotencyScope);
                var policy = new RenderingPolicy(
                    ctx,
                    new CachedPublishedTemplateReader(db, hybridCache),
                    new TenantReadModel(db),
                    idempotencyScope,
                    fakeClock);
                var synth = new DocumentSynthesizer(
                    new DataBindingEngine(Substitute.For<IDatasetExecutionPort>(), hybridCache),
                    new RenderEngineFactory([new HtmlRenderEngine()]),
                    Substitute.For<IPdfRenderer>(),
                    storage,
                    new CachedFontCatalogReader(db, hybridCache));
                var handler = new GenerateDocumentCommandHandler(
                    policy, new DocumentRepository(db), new GenerationLogRepository(db), synth, new UnitOfWork(db));
                var behavior = new IdempotencyBehavior<GenerateDocumentCommand, GenerateDocumentDto>(
                    ctx, new PostgresIdempotencyStore(fixture.AppDataSource, ctx, fakeClock), idempotencyScope, PlatformJsonOptions.Default);

                return await behavior.Handle(cmd, () => handler.Handle(cmd, CancellationToken.None), CancellationToken.None);
            }
        }

        var validVars = """{"customer":{"name":"ACME"}}"""u8.ToArray();
        var fp1 = PayloadFingerprintHasher.Compute("POST:/api/v1/documents", validVars);
        var cmd1 = new GenerateDocumentCommand
        {
            TemplateSlug = "invoice",
            DocumentRef = "INV-PIPEA-001",
            OutputFormat = "Html",
            VariablesUtf8 = validVars,
            AllowRevision = false,
            IdempotencyKey = "idem-pipe-a-1",
            PayloadFingerprint = fp1,
        };

        var created = await RunGenerateAsync(cmd1);
        Assert.Equal(1, created.VersionNumber);

        // Idempotent replay -> identical DocumentId & VersionNumber
        var replayed = await RunGenerateAsync(cmd1);
        Assert.Equal(created.Id, replayed.Id);
        Assert.Equal(1, replayed.VersionNumber);

        // Same Idempotency-Key + different payload -> 422 IDEMPOTENCY_KEY_REUSED
        var reusedEx = await Assert.ThrowsAsync<DomainValidationException>(() => RunGenerateAsync(cmd1 with
        {
            PayloadFingerprint = new string('9', 64),
        }));
        Assert.Equal(ErrorCodes.IdempotencyKeyReused, reusedEx.ErrorCode);

        // New key + duplicate DocumentRef + AllowRevision=false -> 409 DUPLICATE_DOCUMENT_REF
        var conflictEx = await Assert.ThrowsAsync<ConflictException>(() => RunGenerateAsync(cmd1 with
        {
            IdempotencyKey = "idem-pipe-a-2",
            AllowRevision = false,
        }));
        Assert.Equal(ErrorCodes.DuplicateDocumentRef, conflictEx.ErrorCode);

        // New key + AllowRevision=true -> appends Version 2
        var revised = await RunGenerateAsync(cmd1 with
        {
            IdempotencyKey = "idem-pipe-a-3",
            AllowRevision = true,
        });
        Assert.Equal(created.Id, revised.Id);
        Assert.Equal(2, revised.VersionNumber);

        // Invalid schema payload -> throws 422 SCHEMA_VALIDATION_FAILED AND persists GenerationLog(Status=Failed)
        var badVars = """{"customer":{}}"""u8.ToArray();
        var badEx = await Assert.ThrowsAsync<DomainValidationException>(() => RunGenerateAsync(new GenerateDocumentCommand
        {
            TemplateSlug = "invoice",
            DocumentRef = "INV-PIPEA-FAIL",
            OutputFormat = "Html",
            VariablesUtf8 = badVars,
            IdempotencyKey = "idem-pipe-a-4",
            PayloadFingerprint = PayloadFingerprintHasher.Compute("POST:/api/v1/documents", badVars),
        }));
        Assert.Equal(ErrorCodes.SchemaValidationFailed, badEx.ErrorCode);

        using (ctx.BeginTenantScope(tenantA, "user:pipe-a", ActorType.User))
        {
            await using var db = fixture.CreateAppDbContext(ctx, fakeClock);
            var logReader = new RenderingReadModel(db, fixture.AppDataSource, ctx);
            var failedLogs = await logReader.ListAsync(null, 20, "invoice", "Failed", CancellationToken.None);
            Assert.Single(failedLogs.Items);
            Assert.Equal(ErrorCodes.SchemaValidationFailed, failedLogs.Items[0].ErrorCode);
        }
    }

    [Fact]
    public async Task CrossModule_AuthoringCacheInvalidator_Should_Evict_CachedPublishedTemplate_And_FontCatalog()
    {
        var (tenantA, _, templateIdA, _) = await SeedTwoTenantsWithTemplateAAsync();
        var services = new ServiceCollection();
        services.AddFusionCache().AsHybridCache();
        using var sp = services.BuildServiceProvider();
        var hybridCache = sp.GetRequiredService<HybridCache>();
        var invalidator = new AuthoringCacheInvalidator(hybridCache);

        var ctx = new AsyncLocalTenantContext();
        using (ctx.BeginTenantScope(tenantA, "user:cache", ActorType.User))
        {
            await using var db = fixture.CreateAppDbContext(ctx);
            var tplReader = new CachedPublishedTemplateReader(db, hybridCache);
            var fontReader = new CachedFontCatalogReader(db, hybridCache);

            // Warm both Tier B caches
            var initialManifest = await tplReader.GetPublishedBySlugAsync(tenantA.Value, "invoice", null, CancellationToken.None);
            Assert.NotNull(initialManifest);
            Assert.Equal(1, initialManifest!.VersionNumber);
            Assert.Empty(await fontReader.ListTenantFontsAsync(tenantA.Value, CancellationToken.None));

            // Mutate DB: publish Template v2 and upload a Font
            var tplRepo = new TemplateRepository(db);
            var tpl = (await tplRepo.FindByIdWithVersionsAsync(templateIdA, CancellationToken.None))!;
            tpl.AddDraftVersion(
                new TemplateVersionCreationInput
                {
                    Format = TemplateFormat.Html,
                    StorageKey = $"tenants/{tenantA.Value:D}/templates/{templateIdA.Value:D}/v2/template.html",
                    Sha256 = Sha256Hash.Create(new string('3', 64)),
                    VariableSchemaJson = "{}",
                },
                FixedTime.AddMinutes(5));
            tpl.PublishVersion(2, tpl.Version, FixedTime.AddMinutes(6));

            new FontRepository(db).Add(Font.CreateWithId(
                FontId.New(),
                new FontCreationInput
                {
                    TenantId = tenantA,
                    Slug = FontSlug.Create("sarabun-regular"),
                    FileExt = "ttf",
                    FamilyName = "Sarabun",
                    Weight = 400,
                    Style = "normal",
                    StorageKey = $"tenants/{tenantA.Value:D}/fonts/sarabun.ttf",
                    Sha256 = Sha256Hash.Create(new string('4', 64)),
                },
                FixedTime.AddMinutes(6)));
            await db.SaveChangesAsync();

            // Evict via AuthoringCacheInvalidator -> must match exact keys read by Rendering readers
            await invalidator.InvalidateTemplateAsync(tenantA.Value, "invoice", CancellationToken.None);
            await invalidator.InvalidateFontCatalogAsync(tenantA.Value, CancellationToken.None);

            var refreshedManifest = await tplReader.GetPublishedBySlugAsync(tenantA.Value, "invoice", null, CancellationToken.None);
            Assert.Equal(2, refreshedManifest!.VersionNumber);
            var refreshedFonts = await fontReader.ListTenantFontsAsync(tenantA.Value, CancellationToken.None);
            Assert.Single(refreshedFonts);
            Assert.Equal("Sarabun", refreshedFonts[0].FamilyName);

            // Draft version MUST NEVER be returned even when explicitVersion is requested
            tpl.AddDraftVersion(
                new TemplateVersionCreationInput
                {
                    Format = TemplateFormat.Html,
                    StorageKey = $"tenants/{tenantA.Value:D}/templates/{templateIdA.Value:D}/{Guid.CreateVersion7():D}/template.html",
                    Sha256 = Sha256Hash.Create(new string('5', 64)),
                    VariableSchemaJson = "{}",
                },
                FixedTime.AddMinutes(7));
            await db.SaveChangesAsync();

            var draftAttempt = await tplReader.GetPublishedBySlugAsync(tenantA.Value, "invoice", explicitVersion: 3, CancellationToken.None);
            Assert.Null(draftAttempt);
        }
    }

    [Fact]
    public async Task TenantReadModel_GetWebhookTargetAsync_Should_Return_Null_When_Webhook_Is_Disabled()
    {
        var tDisabled = Tenant.Create(TenantSlug.Create("wh-disabled"), "Webhook Disabled", quota: null, FixedTime);
        tDisabled.UpdateDetails(
            "Webhook Disabled",
            WebhookConfig.Create(new Uri("https://hooks.example.com/callback"), "v1:cipher", isEnabled: false),
            allowedEgressCidrs: null,
            FixedTime.AddMinutes(1));

        var tEnabled = Tenant.Create(TenantSlug.Create("wh-enabled"), "Webhook Enabled", quota: null, FixedTime);
        tEnabled.UpdateDetails(
            "Webhook Enabled",
            WebhookConfig.Create(new Uri("https://hooks.example.com/callback"), "v1:cipher", isEnabled: true),
            allowedEgressCidrs: null,
            FixedTime.AddMinutes(1));

        await using (var migDb = fixture.CreateMigratorDbContext())
        {
            migDb.Tenants.AddRange(tDisabled, tEnabled);
            await migDb.SaveChangesAsync();
        }

        await using var db = fixture.CreateAppDbContext(new AsyncLocalTenantContext());
        var reader = new TenantReadModel(db);

        Assert.Null(await reader.GetWebhookTargetAsync(tDisabled.Id.Value, CancellationToken.None));
        var activeTarget = await reader.GetWebhookTargetAsync(tEnabled.Id.Value, CancellationToken.None);
        Assert.NotNull(activeTarget);
        Assert.Equal("https://hooks.example.com/callback", activeTarget!.CallbackUrl.ToString());
    }

    [Fact]
    public async Task CachedPublishedTemplateReader_GetVersionByIdAsync_Should_RejectDraftVersion()
    {
        var tenant = Tenant.Create(TenantSlug.Create("draft-guard-tenant"), "Draft Guard Tenant", quota: null, FixedTime);
        var tplId = TemplateId.New();
        var draftTpl = Template.CreateWithId(
            tplId,
            new TemplateCreationInput
            {
                TenantId = tenant.Id,
                Slug = TemplateSlug.Create("draft-only"),
                Name = "Draft Only",
                InitialVersion = new TemplateVersionCreationInput
                {
                    Format = TemplateFormat.Html,
                    StorageKey = $"tenants/{tenant.Id.Value:D}/templates/{tplId.Value:D}/v1/template.html",
                    Sha256 = Sha256Hash.Create(new string('3', 64)),
                    VariableSchemaJson = "{}",
                },
            },
            FixedTime);

        await using (var migDb = fixture.CreateMigratorDbContext())
        {
            migDb.Tenants.Add(tenant);
            migDb.Templates.Add(draftTpl);
            await migDb.SaveChangesAsync();
        }

        var services = new ServiceCollection();
        services.AddFusionCache().AsHybridCache();
        using var sp = services.BuildServiceProvider();
        var hybridCache = sp.GetRequiredService<HybridCache>();

        var ctx = new AsyncLocalTenantContext();
        using (ctx.BeginTenantScope(tenant.Id, "user:draft", ActorType.User))
        {
            await using var db = fixture.CreateAppDbContext(ctx);
            var reader = new CachedPublishedTemplateReader(db, hybridCache);

            Assert.Null(await reader.GetVersionByIdAsync(tenant.Id.Value, tplId.Value, 1, CancellationToken.None));
            Assert.Null(await reader.GetPublishedBySlugAsync(tenant.Id.Value, "draft-only", explicitVersion: 1, CancellationToken.None));
        }
    }

    [Fact]
    public async Task OutboxRelay_LivePostgres_Should_ClaimDispatchAndMarkProcessed()
    {
        var tenant = Tenant.Create(TenantSlug.Create("outbox-relay-tenant"), "Outbox Relay Tenant", quota: null, FixedTime);
        await using (var migDb = fixture.CreateMigratorDbContext())
        {
            migDb.Tenants.Add(tenant);
            await migDb.SaveChangesAsync();
        }

        var tplId = TemplateId.New();
        var ctx = new AsyncLocalTenantContext();
        using (ctx.BeginTenantScope(tenant.Id, "user:outbox", ActorType.User))
        {
            await using var db = fixture.CreateAppDbContext(ctx);
            var tpl = Template.CreateWithId(
                tplId,
                new TemplateCreationInput
                {
                    TenantId = tenant.Id,
                    Slug = TemplateSlug.Create("outbox-tpl"),
                    Name = "Outbox Template",
                    InitialVersion = new TemplateVersionCreationInput
                    {
                        Format = TemplateFormat.Html,
                        StorageKey = $"tenants/{tenant.Id.Value:D}/templates/{tplId.Value:D}/v1/template.html",
                        Sha256 = Sha256Hash.Create(new string('4', 64)),
                        VariableSchemaJson = "{}",
                    },
                },
                FixedTime);
            tpl.PublishVersion(1, tpl.Version, FixedTime);
            new TemplateRepository(db).Add(tpl);
            await db.SaveChangesAsync();
        }

        var claimStore = new PostgresOutboxClaimStore(fixture.AppDataSource);
        var batch = await claimStore.ClaimDueBatchAsync(10, CancellationToken.None);
        var publishedRecord = Assert.Single(batch, r => r.EventType == nameof(TemplatePublishedDomainEvent));

        DomainEventNotification<TemplatePublishedDomainEvent>? dispatched = null;
        var publisher = Substitute.For<IPublisher>();
        publisher
            .Publish(Arg.Any<INotification>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                dispatched = call.Arg<INotification>() as DomainEventNotification<TemplatePublishedDomainEvent>;
                return Task.CompletedTask;
            });

        var eventBus = new MediatROutboxEventBus(publisher, NullLogger<MediatROutboxEventBus>.Instance);
        await eventBus.PublishAsync(
            publishedRecord.Id,
            publishedRecord.EventType,
            publishedRecord.PayloadJson,
            publishedRecord.TraceId,
            CancellationToken.None);

        Assert.NotNull(dispatched);
        Assert.Equal(tenant.Id.Value, dispatched!.TenantId);
        Assert.Equal("outbox-tpl", dispatched.DomainEvent.Slug);
        Assert.Equal(1, dispatched.DomainEvent.VersionNumber);

        await claimStore.MarkProcessedAsync(publishedRecord.Id, CancellationToken.None);
        var secondClaim = await claimStore.ClaimDueBatchAsync(10, CancellationToken.None);
        Assert.DoesNotContain(secondClaim, r => r.Id == publishedRecord.Id);
    }

    private async Task<(TenantId TenantA, TenantId TenantB, TemplateId TemplateIdA, string TemplateKeyA)> SeedTwoTenantsWithTemplateAAsync()
    {
        var tA = Tenant.Create(TenantSlug.Create("rls-render-a"), "Render Tenant A", quota: null, FixedTime);
        var tB = Tenant.Create(TenantSlug.Create("rls-render-b"), "Render Tenant B", quota: null, FixedTime);

        await using var migDb = fixture.CreateMigratorDbContext();
        migDb.Tenants.AddRange(tA, tB);
        await migDb.SaveChangesAsync();

        var tplId = TemplateId.New();
        var key = $"tenants/{tA.Id.Value:D}/templates/{tplId.Value:D}/v1/template.html";
        const string schema =
            """
            {
              "$schema": "https://json-schema.org/draft/2020-12/schema",
              "type": "object",
              "required": ["customer"],
              "properties": {
                "customer": {
                  "type": "object",
                  "required": ["name"],
                  "properties": { "name": { "type": "string" } }
                }
              }
            }
            """;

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
                    StorageKey = key,
                    Sha256 = Sha256Hash.Create(new string('1', 64)),
                    VariableSchemaJson = schema,
                },
            },
            FixedTime);
        tpl.PublishVersion(1, tpl.Version, FixedTime);
        migDb.Templates.Add(tpl);
        await migDb.SaveChangesAsync();

        return (tA.Id, tB.Id, tplId, key);
    }

    private sealed class TestInMemoryStoragePort : IStoragePort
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
