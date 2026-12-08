using System.Diagnostics;
using System.Security.Cryptography;
using MediatR;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Application.Features.Rendering.ProcessClaimedDocumentJob;

public sealed class ProcessClaimedDocumentJobCommandHandler(
    IRenderingPolicy policy,
    IDocumentJobRepository jobRepository,
    IDocumentJobLeaseController leaseController,
    IBatchJobProcessor batchProcessor,
    IUnitOfWork unitOfWork) : IRequestHandler<ProcessClaimedDocumentJobCommand>
{
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(20);

    public async Task Handle(ProcessClaimedDocumentJobCommand request, CancellationToken cancellationToken)
    {
        var job = await jobRepository.FindByIdWithItemsAsync((DocumentJobId)request.JobId, cancellationToken);
        if (job is null)
        {
            return;
        }

        using var heartbeatCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var heartbeatTask = RunLeaseHeartbeatAsync(request, heartbeatCts.Token);
        try
        {
            await ExecuteJobAsync(job, cancellationToken);
        }
        finally
        {
            await heartbeatCts.CancelAsync();
            try
            {
                await heartbeatTask;
            }
            catch (OperationCanceledException)
            {
                // Expected on normal job completion.
            }
        }
    }

    private async Task ExecuteJobAsync(DocumentJob job, CancellationToken ct)
    {
        PublishedTemplateManifest manifest;
        try
        {
            manifest = await policy.ResolveTemplateVersionByIdAsync(job.TemplateId, job.TemplateVersionNumber, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var classified = ExceptionClassifier.Classify(ex);
            job.FailPermanently(classified.ErrorCode, policy.UtcNow);
            await unitOfWork.CommitAsync(ct);
            return;
        }

        var (_, ext) = RenderingMappings.GetFormatMetadata(job.OutputFormat);
        var state = new BatchRunState(job, manifest, ext, [], []);

        foreach (var item in job.Items.OrderBy(i => i.ItemIndex))
        {
            if (await leaseController.IsCancelRequestedAsync(job.Id.Value, ct))
            {
                job.MarkCanceled(policy.UtcNow);
                await unitOfWork.CommitAsync(ct);
                return;
            }

            if (item.Status == DocumentJobItemStatus.Succeeded)
            {
                var entryPath = BuildArchiveEntryPath(item, state.Extension);
                var existingEntry = await batchProcessor.LoadSucceededEntryAsync(item, entryPath, ct);
                if (existingEntry is not null)
                {
                    state.SucceededEntries.Add(existingEntry);
                }

                continue;
            }

            var transientError = await ProcessSingleItemAsync(state, item, ct);
            if (transientError is not null)
            {
                var delay = ComputeBackoff(job.AttemptCount);
                job.ScheduleTransientRetry(policy.UtcNow.Add(delay), transientError, policy.UtcNow);
                await unitOfWork.CommitAsync(ct);
                return;
            }
        }

        if (await leaseController.IsCancelRequestedAsync(job.Id.Value, ct))
        {
            job.MarkCanceled(policy.UtcNow);
            await unitOfWork.CommitAsync(ct);
            return;
        }

        await FinalizeCompletedJobAsync(state, ct);
    }

    private async Task<string?> ProcessSingleItemAsync(BatchRunState state, DocumentJobItem item, CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            var outcome = await batchProcessor.ProcessItemAsync(state.Job, item, state.Manifest, ct);
            state.Job.RecordItemSucceeded(item.ItemIndex, outcome.DocumentId, outcome.RenderDurationMs, policy.UtcNow);
            await unitOfWork.CommitAsync(ct);
            state.SucceededEntries.Add(new BatchArchiveEntrySpec
            {
                ItemIndex = item.ItemIndex,
                DocumentRef = item.DocumentRef,
                DocumentId = outcome.DocumentId,
                StorageKey = outcome.StorageKey,
                ArchiveEntryPath = BuildArchiveEntryPath(item, state.Extension),
                FileSizeBytes = outcome.FileSizeBytes,
                Sha256Hex = outcome.Sha256Hex,
            });
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            stopwatch.Stop();
            var elapsedMs = (int)Math.Clamp(stopwatch.ElapsedMilliseconds, 0, int.MaxValue);
            var classified = ExceptionClassifier.Classify(ex);
            if (classified.RetryPolicy == WorkerRetryPolicy.Transient)
            {
                return classified.ErrorCode;
            }

            state.Job.RecordItemFailed(item.ItemIndex, classified.ErrorCode, classified.Detail, elapsedMs, policy.UtcNow);
            await batchProcessor.RecordFailedItemLogAsync(
                new BatchItemFailureLogInput
                {
                    Job = state.Job,
                    Item = item,
                    Manifest = state.Manifest,
                    ErrorCode = classified.ErrorCode,
                    RenderDurationMs = elapsedMs,
                },
                ct);
            await unitOfWork.CommitAsync(ct);
            state.FailedItems.Add(new BatchManifestFailedItem
            {
                ItemIndex = item.ItemIndex,
                DocumentRef = item.DocumentRef,
                ErrorCode = classified.ErrorCode,
                ErrorDetail = classified.Detail,
            });
            return null;
        }
    }

    private async Task FinalizeCompletedJobAsync(BatchRunState state, CancellationToken ct)
    {
        var completedAt = policy.UtcNow;
        var finalStatus = ResolveFinalStatusName(state.Job.SucceededCount, state.Job.FailedCount);

        var archive = await batchProcessor.PackageArchiveAsync(
            new BatchArchiveInput
            {
                TenantId = state.Job.TenantId.Value,
                JobId = state.Job.Id.Value,
                FinalStatus = finalStatus,
                TotalCount = state.Job.TotalCount,
                BundleAsZip = state.Job.BundleAsZip && state.SucceededEntries.Count > 0,
                CompletedAt = completedAt,
                SucceededEntries = state.SucceededEntries,
                FailedItems = state.FailedItems,
            },
            ct);

        state.Job.Complete(archive.ArchiveStorageKey, archive.ManifestStorageKey, completedAt);
        await unitOfWork.CommitAsync(ct);
    }

    private sealed record BatchRunState(
        DocumentJob Job,
        PublishedTemplateManifest Manifest,
        string Extension,
        List<BatchArchiveEntrySpec> SucceededEntries,
        List<BatchManifestFailedItem> FailedItems);

    private async Task RunLeaseHeartbeatAsync(ProcessClaimedDocumentJobCommand request, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(HeartbeatInterval);
        while (await timer.WaitForNextTickAsync(ct))
        {
            await leaseController.RenewLeaseAsync(request.JobId, request.WorkerId, request.LeaseDuration, ct);
        }
    }

    private static TimeSpan ComputeBackoff(int attemptCount)
    {
        var exponent = Math.Clamp(attemptCount, 1, 5);
        var baseSeconds = Math.Pow(2, exponent) * 2.0;
        var jitterMs = RandomNumberGenerator.GetInt32(100, 750);
        return TimeSpan.FromSeconds(baseSeconds) + TimeSpan.FromMilliseconds(jitterMs);
    }

    private static string ResolveFinalStatusName(int succeededCount, int failedCount)
    {
        if (failedCount == 0)
        {
            return DocumentJobStatus.Succeeded.ToString();
        }

        return succeededCount > 0
            ? DocumentJobStatus.PartiallySucceeded.ToString()
            : DocumentJobStatus.Failed.ToString();
    }

    private static string BuildArchiveEntryPath(DocumentJobItem item, string extension) =>
        $"{item.ItemIndex:D4}_{SanitizeEntryName(item.DocumentRef, item.ItemIndex)}.{extension}";

    private static string SanitizeEntryName(string documentRef, int itemIndex)
    {
        var cleaned = new string([.. documentRef.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_')]);
        return string.IsNullOrWhiteSpace(cleaned) ? $"item-{itemIndex}" : cleaned;
    }
}
