using System.Diagnostics;
using MediatR;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Application.Features.Rendering.GenerateDocument;

public sealed class GenerateDocumentCommandHandler(
    IRenderingPolicy policy,
    IDocumentRepository documentRepository,
    IGenerationLogRepository logRepository,
    IDocumentSynthesizer synthesizer,
    IUnitOfWork unitOfWork) : IRequestHandler<GenerateDocumentCommand, GenerateDocumentDto>
{
    public async Task<GenerateDocumentDto> Handle(GenerateDocumentCommand request, CancellationToken cancellationToken)
    {
        var outputFormat = RenderingMappings.ParseOutputFormat(request.OutputFormat);
        var manifest = await policy.ResolveActiveTemplateAsync(request.TemplateSlug, request.TemplateVersionNumber, cancellationToken);
        RenderingMappings.EnsureConversionSupported(manifest.Format, outputFormat);

        var now = policy.UtcNow;
        var existing = await EnsureQuotaAndResolveExistingAsync(request, now, cancellationToken);
        var documentId = existing?.Id ?? DocumentId.New();
        var documentVersionId = Guid.CreateVersion7();

        var synthCtx = new SynthesisContext
        {
            Request = request,
            Manifest = manifest,
            DocumentId = documentId,
            DocumentVersionId = documentVersionId,
            OutputFormat = outputFormat,
            Now = now,
        };
        var artifact = await SynthesizeOrRecordFailureAsync(synthCtx, cancellationToken);
        return await CommitWithAuditOrCompensateAsync(
            new CommitSpec
            {
                Request = request,
                Manifest = manifest,
                Existing = existing,
                DocumentId = documentId,
                DocumentVersionId = documentVersionId,
                OutputFormat = outputFormat,
                Artifact = artifact,
                Now = now,
            },
            cancellationToken);
    }

    private async Task<SynthesizedArtifact> SynthesizeOrRecordFailureAsync(SynthesisContext ctx, CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            return await synthesizer.SynthesizeAndUploadAsync(
                new SynthesisUploadInput
                {
                    TenantId = policy.CurrentTenantId.Value,
                    DocumentId = ctx.DocumentId.Value,
                    DocumentVersionId = ctx.DocumentVersionId,
                    Manifest = ctx.Manifest,
                    VariablesUtf8 = ctx.Request.VariablesUtf8,
                    DatasetParamsUtf8 = ctx.Request.DatasetParamsUtf8,
                    OutputFormat = ctx.OutputFormat,
                    RenderProfileOverride = ctx.Request.RenderProfileOverride,
                    Timestamp = ctx.Now,
                },
                ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            stopwatch.Stop();
            var elapsedMs = (int)Math.Clamp(stopwatch.ElapsedMilliseconds, 0, int.MaxValue);
            var classified = ExceptionClassifier.Classify(ex);
            await TryPersistFailureLogAsync(ctx, classified.ErrorCode, elapsedMs);
            throw;
        }
    }

    private async Task TryPersistFailureLogAsync(SynthesisContext ctx, string errorCode, int renderDurationMs)
    {
        AuditPayloadPreparation? audit = null;
        try
        {
            var logId = GenerationLogId.New();
            audit = await synthesizer.PrepareAuditPayloadAsync(
                policy.CurrentTenantId.Value, logId.Value, ctx.Request.VariablesUtf8, ctx.Now, CancellationToken.None);

            logRepository.Add(GenerationLog.Create(
                new GenerationLogCreationInput
                {
                    Id = logId,
                    TenantId = policy.CurrentTenantId,
                    TemplateSlug = ctx.Manifest.Slug,
                    TemplateVersionNumber = ctx.Manifest.VersionNumber,
                    Pipeline = ExecutionPipeline.SyncSingle,
                    OutputFormat = ctx.OutputFormat,
                    Status = GenerationLogStatus.Failed,
                    CallerIdentity = policy.CallerIdentity,
                    PayloadSha256 = Sha256Hash.Create(audit.PayloadSha256Hex),
                    PayloadSizeBytes = audit.PayloadSizeBytes,
                    PayloadInlineJson = audit.PayloadInlineJson,
                    PayloadStorageKey = audit.PayloadStorageKey,
                    RenderDurationMs = Math.Max(0, renderDurationMs),
                    ErrorCode = errorCode,
                },
                ctx.Now));

            await unitOfWork.CommitAsync(CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Activity.Current?.AddEvent(new ActivityEvent("failed_log_persist_error", tags: new ActivityTagsCollection
            {
                ["error"] = ex.GetType().Name,
            }));

            if (!string.IsNullOrWhiteSpace(audit?.PayloadStorageKey))
            {
                await synthesizer.TryDeleteOrphanAsync(audit.PayloadStorageKey, CancellationToken.None);
            }
        }
    }

    private sealed record SynthesisContext
    {
        public required GenerateDocumentCommand Request { get; init; }

        public required PublishedTemplateManifest Manifest { get; init; }

        public required DocumentId DocumentId { get; init; }

        public required Guid DocumentVersionId { get; init; }

        public required OutputFormat OutputFormat { get; init; }

        public required DateTimeOffset Now { get; init; }
    }

    private async Task<Document?> EnsureQuotaAndResolveExistingAsync(GenerateDocumentCommand request, DateTimeOffset now, CancellationToken ct)
    {
        var monthStart = new DateTimeOffset(now.Year, now.Month, 1, 0, 0, 0, TimeSpan.Zero);
        var monthlyCount = await documentRepository.CountCreatedInMonthAsync(monthStart, monthStart.AddMonths(1), ct);
        await policy.EnsureMonthlyQuotaAsync(monthlyCount, ct);

        var existing = await documentRepository.FindByRefWithVersionsAsync(request.DocumentRef.Trim(), ct);
        if (existing is not null && !request.AllowRevision)
        {
            throw ConflictException.DuplicateDocumentRef(request.DocumentRef.Trim());
        }

        return existing;
    }

    private async Task<GenerateDocumentDto> CommitWithAuditOrCompensateAsync(CommitSpec spec, CancellationToken ct)
    {
        var logId = GenerationLogId.New();
        AuditPayloadPreparation? audit = null;
        try
        {
            audit = await synthesizer.PrepareAuditPayloadAsync(
                policy.CurrentTenantId.Value, logId.Value, spec.Request.VariablesUtf8, spec.Now, ct);

            var versionInput = new DocumentVersionInput
            {
                VersionId = spec.DocumentVersionId,
                TemplateVersionNumber = spec.Manifest.VersionNumber,
                OutputFormat = spec.OutputFormat,
                StorageKey = spec.Artifact.StorageKey,
                FileSizeBytes = spec.Artifact.FileSizeBytes,
                Sha256 = Sha256Hash.Create(spec.Artifact.Sha256Hex),
            };

            Document doc;
            DocumentVersion version;
            if (spec.Existing is null)
            {
                doc = Document.CreateWithId(
                    spec.DocumentId,
                    new DocumentCreationInput
                    {
                        TenantId = policy.CurrentTenantId,
                        DocumentRef = spec.Request.DocumentRef,
                        TemplateId = spec.Manifest.TemplateId,
                        InitialVersion = versionInput,
                    },
                    spec.Now);
                version = doc.Versions.Single();
                documentRepository.Add(doc);
            }
            else
            {
                doc = spec.Existing;
                version = doc.AppendRevision(versionInput, spec.Request.AllowRevision, spec.Now);
            }

            logRepository.Add(BuildSuccessLog(logId, spec, audit));
            var dto = doc.ToGenerateDto(version, spec.Artifact.RenderDurationMs);
            policy.SetIdempotencyResponse(dto);
            await unitOfWork.CommitAsync(ct);
            return dto;
        }
        catch
        {
            await synthesizer.TryDeleteOrphanAsync(spec.Artifact.StorageKey, CancellationToken.None);
            if (!string.IsNullOrWhiteSpace(audit?.PayloadStorageKey))
            {
                await synthesizer.TryDeleteOrphanAsync(audit.PayloadStorageKey, CancellationToken.None);
            }

            throw;
        }
    }

    private GenerationLog BuildSuccessLog(GenerationLogId logId, CommitSpec spec, AuditPayloadPreparation audit) =>
        GenerationLog.Create(
            new GenerationLogCreationInput
            {
                Id = logId,
                TenantId = policy.CurrentTenantId,
                DocumentId = spec.DocumentId.Value,
                TemplateSlug = spec.Manifest.Slug,
                TemplateVersionNumber = spec.Manifest.VersionNumber,
                Pipeline = ExecutionPipeline.SyncSingle,
                OutputFormat = spec.OutputFormat,
                Status = GenerationLogStatus.Succeeded,
                CallerIdentity = policy.CallerIdentity,
                PayloadSha256 = Sha256Hash.Create(audit.PayloadSha256Hex),
                PayloadSizeBytes = audit.PayloadSizeBytes,
                PayloadInlineJson = audit.PayloadInlineJson,
                PayloadStorageKey = audit.PayloadStorageKey,
                RenderDurationMs = spec.Artifact.RenderDurationMs,
            },
            spec.Now);

    private sealed record CommitSpec
    {
        public required GenerateDocumentCommand Request { get; init; }

        public required PublishedTemplateManifest Manifest { get; init; }

        public Document? Existing { get; init; }

        public required DocumentId DocumentId { get; init; }

        public required Guid DocumentVersionId { get; init; }

        public required OutputFormat OutputFormat { get; init; }

        public required SynthesizedArtifact Artifact { get; init; }

        public required DateTimeOffset Now { get; init; }
    }
}
