using System.IO.Compression;
using System.Text;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Application.Features.Rendering.CancelDocumentJob;
using SmkDoc.Application.Features.Rendering.EnqueueDocumentJob;
using SmkDoc.Application.Features.Rendering.GenerateDocument;
using SmkDoc.Application.Features.Rendering.GetGenerationLogPayload;
using SmkDoc.Application.Features.Rendering.PreviewDocument;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Rendering;
using Xunit;

namespace SmkDoc.Tests.Unit.Rendering;

public sealed class RenderingHandlersTests
{
    private static readonly DateTimeOffset FixedTime = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task GenerateDocument_Should_Compensate_Both_Document_And_ExternalAudit_On_Commit_Failure()
    {
        var tenantId = TenantId.New();
        var policy = Substitute.For<IRenderingPolicy>();
        policy.CurrentTenantId.Returns(tenantId);
        policy.CallerIdentity.Returns("user:test");
        policy.UtcNow.Returns(FixedTime);
        policy.ResolveActiveTemplateAsync("invoice", null, Arg.Any<CancellationToken>())
            .Returns(CreateHtmlManifest(tenantId.Value));

        var docRepo = Substitute.For<IDocumentRepository>();
        docRepo.CountCreatedInMonthAsync(Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(0);
        docRepo.FindByRefWithVersionsAsync("INV-100", Arg.Any<CancellationToken>())
            .Returns((Document?)null);

        const string docKey = "tenants/t/documents/2026/12/d.pdf";
        const string auditKey = "tenants/t/audit-payloads/2026/12/l.json.gz";
        var synthesizer = Substitute.For<IDocumentSynthesizer>();
        synthesizer.SynthesizeAndUploadAsync(Arg.Any<SynthesisUploadInput>(), Arg.Any<CancellationToken>())
            .Returns(new SynthesizedArtifact
            {
                StorageKey = docKey,
                FileSizeBytes = 5000,
                Sha256Hex = new string('a', 64),
                RenderDurationMs = 180,
            });
        synthesizer.PrepareAuditPayloadAsync(tenantId.Value, Arg.Any<Guid>(), Arg.Any<ReadOnlyMemory<byte>>(), FixedTime, Arg.Any<CancellationToken>())
            .Returns(new AuditPayloadPreparation
            {
                PayloadSha256Hex = new string('b', 64),
                PayloadSizeBytes = 20_000,
                PayloadStorageKey = auditKey,
            });

        var uow = Substitute.For<IUnitOfWork>();
        uow.CommitAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("DB commit failed"));

        var handler = new GenerateDocumentCommandHandler(
            policy, docRepo, Substitute.For<IGenerationLogRepository>(), synthesizer, uow);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(
            new GenerateDocumentCommand
            {
                TemplateSlug = "invoice",
                DocumentRef = "INV-100",
                OutputFormat = "Pdf",
                VariablesUtf8 = """{"customer":"ACME"}"""u8.ToArray(),
                IdempotencyKey = "idem-1",
                PayloadFingerprint = new string('c', 64),
            },
            CancellationToken.None));

        await synthesizer.Received(1).TryDeleteOrphanAsync(docKey, CancellationToken.None);
        await synthesizer.Received(1).TryDeleteOrphanAsync(auditKey, CancellationToken.None);
    }

    [Fact]
    public async Task PreviewDocument_Should_Render_Ephemerally_Without_Any_Persistence_Or_Upload()
    {
        var tenantId = TenantId.New();
        var policy = Substitute.For<IRenderingPolicy>();
        policy.CurrentTenantId.Returns(tenantId);

        var synthesizer = Substitute.For<IDocumentSynthesizer>();
        await using var previewStream = new MemoryStream("<h1>Preview</h1>"u8.ToArray());
        synthesizer.RenderPreviewStreamAsync(Arg.Any<PreviewRenderInput>(), Arg.Any<CancellationToken>())
            .Returns(new BinaryStreamDto
            {
                Content = previewStream,
                ContentType = "text/html; charset=utf-8",
                FileName = "preview.html",
                Sha256Hex = new string('d', 64),
                FileSizeBytes = previewStream.Length,
            });

        var handler = new PreviewDocumentCommandHandler(policy, synthesizer);
        var result = await handler.Handle(
            new PreviewDocumentCommand
            {
                InlineTemplateContent = "<h1>{{ title }}</h1>",
                InlineTemplateFormat = "Html",
                OutputFormat = "Html",
                VariablesUtf8 = """{"title":"Hello"}"""u8.ToArray(),
            },
            CancellationToken.None);

        Assert.Equal("preview.html", result.FileName);
        await synthesizer.DidNotReceive().SynthesizeAndUploadAsync(Arg.Any<SynthesisUploadInput>(), Arg.Any<CancellationToken>());
        await synthesizer.DidNotReceive().PrepareAuditPayloadAsync(
            Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<ReadOnlyMemory<byte>>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EnqueueDocumentJob_Should_Commit_And_Set_IdempotencyResponse_Atomically()
    {
        var tenantId = TenantId.New();
        var policy = Substitute.For<IRenderingPolicy>();
        policy.CurrentTenantId.Returns(tenantId);
        policy.UtcNow.Returns(FixedTime);
        policy.ResolveActiveTemplateAsync("invoice", null, Arg.Any<CancellationToken>())
            .Returns(CreateHtmlManifest(tenantId.Value));

        var jobRepo = Substitute.For<IDocumentJobRepository>();
        var queue = Substitute.For<IDocumentJobQueue>();
        var uow = Substitute.For<IUnitOfWork>();

        var handler = new EnqueueDocumentJobCommandHandler(policy, jobRepo, queue, uow);
        var dto = await handler.Handle(
            new EnqueueDocumentJobCommand
            {
                TemplateSlug = "invoice",
                OutputFormat = "Pdf",
                BundleAsZip = true,
                Items = [new EnqueueDocumentJobItemInput("INV-1", """{"amount":100}""")],
                IdempotencyKey = "batch-1",
                PayloadFingerprint = new string('e', 64),
            },
            CancellationToken.None);

        Assert.Equal("Queued", dto.Status);
        Assert.Equal(1, dto.TotalCount);
        jobRepo.Received(1).Add(Arg.Any<DocumentJob>());
        policy.Received(1).SetIdempotencyResponse(Arg.Any<DocumentJobStatusDto>());
        await uow.Received(1).CommitAsync(CancellationToken.None);
    }

    [Fact]
    public async Task GetGenerationLogPayload_Should_Decompress_External_Gzip_Payload_From_Storage()
    {
        var logId = Guid.CreateVersion7();
        const string expectedJson = """{"customer":"บริษัท ทดสอบ จำกัด","total":1250.50}""";
        const string storageKey = "tenants/t/audit-payloads/2026/12/log.json.gz";

        var readModel = Substitute.For<IGenerationLogReadModel>();
        readModel.FindPayloadRecordAsync(logId, Arg.Any<CancellationToken>())
            .Returns(new GenerationLogPayloadRecord
            {
                LogId = logId,
                PayloadSha256Hex = new string('f', 64),
                PayloadSizeBytes = 20_000,
                PayloadStorageKey = storageKey,
            });

        var gzipStream = new MemoryStream();
        await using (var gz = new GZipStream(gzipStream, CompressionLevel.Optimal, leaveOpen: true))
        {
            await gz.WriteAsync(Encoding.UTF8.GetBytes(expectedJson));
        }

        gzipStream.Position = 0;

        var storage = Substitute.For<IStoragePort>();
        storage.DownloadAsync(storageKey, Arg.Any<CancellationToken>()).Returns(gzipStream);

        var handler = new GetGenerationLogPayloadQueryHandler(readModel, storage);
        var dto = await handler.Handle(new GetGenerationLogPayloadQuery(logId), CancellationToken.None);

        Assert.Equal(expectedJson, dto.PayloadJson);
    }

    [Fact]
    public async Task CancelDocumentJob_WhenRunning_Should_Signal_LeaseController_Without_Committing_VersionBump()
    {
        var tenantId = TenantId.New();
        var job = DocumentJob.Create(
            new DocumentJobCreationInput
            {
                TenantId = tenantId,
                TemplateId = Guid.CreateVersion7(),
                TemplateVersionNumber = 1,
                OutputFormat = OutputFormat.Html,
                BundleAsZip = true,
                Items = [new DocumentJobItemSpec { ItemIndex = 0, DocumentRef = "INV-1", VariablesJson = "{}" }],
            },
            FixedTime);
        typeof(DocumentJob).GetProperty(nameof(DocumentJob.Status))!.SetValue(job, DocumentJobStatus.Running);

        var jobRepo = Substitute.For<IDocumentJobRepository>();
        jobRepo.FindByIdWithItemsAsync(job.Id, Arg.Any<CancellationToken>()).Returns(job);
        var leaseController = Substitute.For<IDocumentJobLeaseController>();
        var uow = Substitute.For<IUnitOfWork>();

        var handler = new CancelDocumentJobCommandHandler(jobRepo, leaseController, uow, TimeProvider.System);
        var dto = await handler.Handle(new CancelDocumentJobCommand(job.Id.Value), CancellationToken.None);

        Assert.True(dto.CancelRequested);
        await leaseController.Received(1).RequestCancelSignalAsync(job.Id.Value, CancellationToken.None);
        await uow.DidNotReceive().CommitAsync(Arg.Any<CancellationToken>());
    }

    private static PublishedTemplateManifest CreateHtmlManifest(Guid tenantId) =>
        new()
        {
            TemplateId = Guid.CreateVersion7(),
            TenantId = tenantId,
            Slug = "invoice",
            VersionNumber = 1,
            Format = "Html",
            StorageKey = "tenants/t/templates/tpl/v1/template.html",
            Sha256Hex = new string('a', 64),
            VariableSchemaJson = "{}",
            RenderProfile = new RenderProfileDto(),
            DatasetBindings = [],
            IsActive = true,
        };
}
