using System.Text;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed class BatchJobProcessor(
    IRenderingPolicy policy,
    IDocumentRepository documentRepository,
    IGenerationLogRepository logRepository,
    IDocumentSynthesizer synthesizer) : IBatchJobProcessor
{
    public async Task<BatchItemOutcome> ProcessItemAsync(
        DocumentJob job,
        DocumentJobItem item,
        PublishedTemplateManifest manifest,
        CancellationToken ct)
    {
        var tenantId = policy.CurrentTenantId;
        var now = policy.UtcNow;
        var payloadBytes = Encoding.UTF8.GetBytes(item.VariablesJson);
        var existing = await documentRepository.FindByRefWithVersionsAsync(item.DocumentRef, ct);
        var documentId = existing?.Id ?? DocumentId.New();

        var artifact = await synthesizer.SynthesizeAndUploadAsync(
            new SynthesisUploadInput
            {
                TenantId = tenantId.Value,
                DocumentId = documentId.Value,
                Manifest = manifest,
                VariablesUtf8 = payloadBytes,
                OutputFormat = job.OutputFormat,
                Timestamp = now,
            },
            ct);

        var logId = GenerationLogId.New();
        var audit = await synthesizer.PrepareAuditPayloadAsync(tenantId.Value, logId.Value, payloadBytes, now, ct);

        var versionInput = new DocumentVersionInput
        {
            TemplateVersionNumber = manifest.VersionNumber,
            OutputFormat = job.OutputFormat,
            StorageKey = artifact.StorageKey,
            FileSizeBytes = artifact.FileSizeBytes,
            Sha256 = Sha256Hash.Create(artifact.Sha256Hex),
        };

        if (existing is null)
        {
            documentRepository.Add(Document.CreateWithId(
                documentId,
                new DocumentCreationInput
                {
                    TenantId = tenantId,
                    DocumentRef = item.DocumentRef,
                    TemplateId = manifest.TemplateId,
                    InitialVersion = versionInput,
                },
                now));
        }
        else
        {
            existing.AppendRevision(versionInput, allowRevision: true, now);
        }

        logRepository.Add(GenerationLog.Create(
            new GenerationLogCreationInput
            {
                Id = logId,
                TenantId = tenantId,
                DocumentId = documentId.Value,
                DocumentJobId = job.Id.Value,
                TemplateSlug = manifest.Slug,
                TemplateVersionNumber = manifest.VersionNumber,
                Pipeline = ExecutionPipeline.AsyncBatch,
                OutputFormat = job.OutputFormat,
                Status = GenerationLogStatus.Succeeded,
                CallerIdentity = policy.CallerIdentity,
                PayloadSha256 = Sha256Hash.Create(audit.PayloadSha256Hex),
                PayloadSizeBytes = audit.PayloadSizeBytes,
                PayloadInlineJson = audit.PayloadInlineJson,
                PayloadStorageKey = audit.PayloadStorageKey,
                RenderDurationMs = artifact.RenderDurationMs,
            },
            now));

        return new BatchItemOutcome
        {
            DocumentId = documentId.Value,
            StorageKey = artifact.StorageKey,
            FileSizeBytes = artifact.FileSizeBytes,
            Sha256Hex = artifact.Sha256Hex,
            RenderDurationMs = artifact.RenderDurationMs,
        };
    }

    public Task<BatchArchiveResult> PackageArchiveAsync(BatchArchiveInput input, CancellationToken ct) =>
        synthesizer.PackageBatchArchiveAsync(input, ct);
}
