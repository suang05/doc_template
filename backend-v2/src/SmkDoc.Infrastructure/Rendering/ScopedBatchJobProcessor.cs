using System.Text;
using Microsoft.Extensions.DependencyInjection;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Infrastructure.Rendering;

public sealed class ScopedBatchJobProcessor(
    IServiceScopeFactory scopeFactory,
    ITenantContext tenantContext,
    IDocumentReadModel documentReadModel,
    IDocumentSynthesizer synthesizer) : IBatchJobProcessor
{
    public async Task<BatchItemOutcome> ProcessItemAsync(
        DocumentJob job,
        DocumentJobItem item,
        PublishedTemplateManifest manifest,
        CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var callerIdentity = tenantContext.CallerIdentity;

        await using var itemScope = scopeFactory.CreateAsyncScope();
        var sp = itemScope.ServiceProvider;
        using var tenantLease = sp.GetRequiredService<ITenantScope>()
            .BeginTenantScope(tenantId, callerIdentity, tenantContext.ActorType, tenantContext.ActorId);

        var policy = sp.GetRequiredService<IRenderingPolicy>();
        var documentRepository = sp.GetRequiredService<IDocumentRepository>();
        var itemSynthesizer = sp.GetRequiredService<IDocumentSynthesizer>();

        var now = policy.UtcNow;
        var payloadBytes = Encoding.UTF8.GetBytes(item.VariablesJson);
        var existing = await documentRepository.FindByRefWithVersionsAsync(item.DocumentRef, ct);
        var documentId = existing?.Id ?? DocumentId.New();
        var documentVersionId = Guid.CreateVersion7();

        var artifact = await itemSynthesizer.SynthesizeAndUploadAsync(
            new SynthesisUploadInput
            {
                TenantId = tenantId.Value,
                DocumentId = documentId.Value,
                DocumentVersionId = documentVersionId,
                Manifest = manifest,
                VariablesUtf8 = payloadBytes,
                OutputFormat = job.OutputFormat,
                Timestamp = now,
            },
            ct);

        await PersistSucceededItemOrCleanupAsync(
            sp,
            new ItemPersistenceContext(
                tenantId,
                callerIdentity,
                job,
                item,
                manifest,
                existing,
                documentId,
                documentVersionId,
                payloadBytes,
                artifact,
                now),
            ct);

        return new BatchItemOutcome
        {
            DocumentId = documentId.Value,
            StorageKey = artifact.StorageKey,
            FileSizeBytes = artifact.FileSizeBytes,
            Sha256Hex = artifact.Sha256Hex,
            RenderDurationMs = artifact.RenderDurationMs,
        };
    }

    public async Task<BatchArchiveEntrySpec?> LoadSucceededEntryAsync(
        DocumentJobItem item,
        string archiveEntryPath,
        CancellationToken ct)
    {
        if (item.DocumentId is not { } documentId)
        {
            return null;
        }

        var target = await documentReadModel.FindDownloadTargetAsync(documentId, versionNumber: null, ct);
        if (target is null)
        {
            return null;
        }

        return new BatchArchiveEntrySpec
        {
            ItemIndex = item.ItemIndex,
            DocumentRef = item.DocumentRef,
            DocumentId = documentId,
            StorageKey = target.StorageKey,
            ArchiveEntryPath = archiveEntryPath,
            FileSizeBytes = target.FileSizeBytes,
            Sha256Hex = target.Sha256Hex,
        };
    }

    public async Task RecordFailedItemLogAsync(
        BatchItemFailureLogInput input,
        CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var callerIdentity = tenantContext.CallerIdentity;

        await using var itemScope = scopeFactory.CreateAsyncScope();
        var sp = itemScope.ServiceProvider;
        using var tenantLease = sp.GetRequiredService<ITenantScope>()
            .BeginTenantScope(tenantId, callerIdentity, tenantContext.ActorType, tenantContext.ActorId);

        var policy = sp.GetRequiredService<IRenderingPolicy>();
        var itemSynthesizer = sp.GetRequiredService<IDocumentSynthesizer>();
        var logRepository = sp.GetRequiredService<IGenerationLogRepository>();
        var itemUnitOfWork = sp.GetRequiredService<IUnitOfWork>();

        var now = policy.UtcNow;
        var logId = GenerationLogId.New();
        var payloadBytes = Encoding.UTF8.GetBytes(input.Item.VariablesJson);
        var audit = await itemSynthesizer.PrepareAuditPayloadAsync(tenantId.Value, logId.Value, payloadBytes, now, ct);

        try
        {
            logRepository.Add(GenerationLog.Create(
                new GenerationLogCreationInput
                {
                    Id = logId,
                    TenantId = tenantId,
                    DocumentJobId = input.Job.Id.Value,
                    TemplateSlug = input.Manifest.Slug,
                    TemplateVersionNumber = input.Manifest.VersionNumber,
                    Pipeline = ExecutionPipeline.AsyncBatch,
                    OutputFormat = input.Job.OutputFormat,
                    Status = GenerationLogStatus.Failed,
                    CallerIdentity = callerIdentity,
                    PayloadSha256 = Sha256Hash.Create(audit.PayloadSha256Hex),
                    PayloadSizeBytes = audit.PayloadSizeBytes,
                    PayloadInlineJson = audit.PayloadInlineJson,
                    PayloadStorageKey = audit.PayloadStorageKey,
                    RenderDurationMs = Math.Max(0, input.RenderDurationMs),
                    ErrorCode = input.ErrorCode,
                },
                now));

            await itemUnitOfWork.CommitAsync(ct);
        }
        catch
        {
            if (audit.PayloadStorageKey is { } auditKey)
            {
                await itemSynthesizer.TryDeleteOrphanAsync(auditKey, CancellationToken.None);
            }

            throw;
        }
    }

    public Task<BatchArchiveResult> PackageArchiveAsync(BatchArchiveInput input, CancellationToken ct) =>
        synthesizer.PackageBatchArchiveAsync(input, ct);

    private static async Task PersistSucceededItemOrCleanupAsync(
        IServiceProvider sp,
        ItemPersistenceContext ctx,
        CancellationToken ct)
    {
        var itemSynthesizer = sp.GetRequiredService<IDocumentSynthesizer>();
        var documentRepository = sp.GetRequiredService<IDocumentRepository>();
        var logRepository = sp.GetRequiredService<IGenerationLogRepository>();
        var itemUnitOfWork = sp.GetRequiredService<IUnitOfWork>();

        AuditPayloadPreparation? audit = null;
        try
        {
            var logId = GenerationLogId.New();
            audit = await itemSynthesizer.PrepareAuditPayloadAsync(
                ctx.TenantId.Value, logId.Value, ctx.PayloadBytes, ctx.Now, ct);

            var versionInput = new DocumentVersionInput
            {
                VersionId = ctx.DocumentVersionId,
                TemplateVersionNumber = ctx.Manifest.VersionNumber,
                OutputFormat = ctx.Job.OutputFormat,
                StorageKey = ctx.Artifact.StorageKey,
                FileSizeBytes = ctx.Artifact.FileSizeBytes,
                Sha256 = Sha256Hash.Create(ctx.Artifact.Sha256Hex),
            };

            if (ctx.Existing is null)
            {
                documentRepository.Add(Document.CreateWithId(
                    ctx.DocumentId,
                    new DocumentCreationInput
                    {
                        TenantId = ctx.TenantId,
                        DocumentRef = ctx.Item.DocumentRef,
                        TemplateId = ctx.Manifest.TemplateId,
                        InitialVersion = versionInput,
                    },
                    ctx.Now));
            }
            else
            {
                ctx.Existing.AppendRevision(versionInput, allowRevision: true, ctx.Now);
            }

            logRepository.Add(GenerationLog.Create(
                new GenerationLogCreationInput
                {
                    Id = logId,
                    TenantId = ctx.TenantId,
                    DocumentId = ctx.DocumentId.Value,
                    DocumentJobId = ctx.Job.Id.Value,
                    TemplateSlug = ctx.Manifest.Slug,
                    TemplateVersionNumber = ctx.Manifest.VersionNumber,
                    Pipeline = ExecutionPipeline.AsyncBatch,
                    OutputFormat = ctx.Job.OutputFormat,
                    Status = GenerationLogStatus.Succeeded,
                    CallerIdentity = ctx.CallerIdentity,
                    PayloadSha256 = Sha256Hash.Create(audit.PayloadSha256Hex),
                    PayloadSizeBytes = audit.PayloadSizeBytes,
                    PayloadInlineJson = audit.PayloadInlineJson,
                    PayloadStorageKey = audit.PayloadStorageKey,
                    RenderDurationMs = ctx.Artifact.RenderDurationMs,
                },
                ctx.Now));

            await itemUnitOfWork.CommitAsync(ct);
        }
        catch
        {
            await itemSynthesizer.TryDeleteOrphanAsync(ctx.Artifact.StorageKey, CancellationToken.None);
            if (audit?.PayloadStorageKey is { } auditKey)
            {
                await itemSynthesizer.TryDeleteOrphanAsync(auditKey, CancellationToken.None);
            }

            throw;
        }
    }

    private sealed record ItemPersistenceContext(
        TenantId TenantId,
        string CallerIdentity,
        DocumentJob Job,
        DocumentJobItem Item,
        PublishedTemplateManifest Manifest,
        Document? Existing,
        DocumentId DocumentId,
        Guid DocumentVersionId,
        byte[] PayloadBytes,
        SynthesizedArtifact Artifact,
        DateTimeOffset Now);
}
