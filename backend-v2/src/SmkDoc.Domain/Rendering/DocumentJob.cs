using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Domain.Rendering;

public sealed class DocumentJob : AggregateRoot<DocumentJobId>, IMustHaveTenant
{
    public const int MaxItemsPerBatch = 500;
    public const int MaxAttempts = 3;

    private readonly List<DocumentJobItem> _items = [];

    private DocumentJob()
    {
    }

    public TenantId TenantId { get; private set; }

    public Guid TemplateId { get; private set; }

    public int TemplateVersionNumber { get; private set; }

    public OutputFormat OutputFormat { get; private set; }

    public DocumentJobStatus Status { get; private set; }

    public int TotalCount { get; private set; }

    public int SucceededCount { get; private set; }

    public int FailedCount { get; private set; }

    public bool BundleAsZip { get; private set; }

    public string? ArchiveStorageKey { get; private set; }

    public string? ManifestStorageKey { get; private set; }

    public bool CancelRequested { get; private set; }

    public int AttemptCount { get; private set; }

    public DateTimeOffset NextAvailableAt { get; private set; }

    public string? LeaseOwner { get; private set; }

    public DateTimeOffset? LeaseExpiresAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public IReadOnlyCollection<DocumentJobItem> Items => _items.AsReadOnly();

    public static DocumentJob Create(DocumentJobCreationInput input, DateTimeOffset now)
    {
        if (input.TemplateId == Guid.Empty)
        {
            throw DomainValidationException.Required(nameof(input.TemplateId));
        }

        if (input.TemplateVersionNumber < 1)
        {
            throw DomainValidationException.InvalidFormat(nameof(input.TemplateVersionNumber), "Template version number must be >= 1.");
        }

        if (input.OutputFormat == OutputFormat.None)
        {
            throw DomainValidationException.InvalidFormat(nameof(input.OutputFormat), "Output format is required.");
        }

        if (input.Items.Count is < 1 or > MaxItemsPerBatch)
        {
            throw DomainValidationException.InvalidFormat(
                nameof(input.Items),
                $"Batch job must contain between 1 and {MaxItemsPerBatch} items.");
        }

        var jobId = DocumentJobId.New();
        var job = new DocumentJob
        {
            Id = jobId,
            TenantId = input.TenantId,
            TemplateId = input.TemplateId,
            TemplateVersionNumber = input.TemplateVersionNumber,
            OutputFormat = input.OutputFormat,
            Status = DocumentJobStatus.Queued,
            TotalCount = input.Items.Count,
            SucceededCount = 0,
            FailedCount = 0,
            BundleAsZip = input.BundleAsZip,
            CancelRequested = false,
            AttemptCount = 0,
            NextAvailableAt = now,
        };
        job.InitializeRoot(now);

        var seenRefs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var spec in input.Items)
        {
            var trimmedRef = spec.DocumentRef?.Trim();
            if (!string.IsNullOrWhiteSpace(trimmedRef) && !seenRefs.Add(trimmedRef))
            {
                var pointer = $"/items/{spec.ItemIndex}/documentRef";
                throw DomainValidationException.FromErrors(
                    $"Duplicate document reference '{trimmedRef}' in batch.",
                    [new FieldValidationError(pointer, "DUPLICATE_DOCUMENT_REF", $"Duplicate documentRef '{trimmedRef}' within the same batch.")]);
            }

            job._items.Add(DocumentJobItem.Create(input.TenantId, jobId, spec, now));
        }

        return job;
    }

    public void RequestCancel(DateTimeOffset now)
    {
        if (Status is DocumentJobStatus.Succeeded or DocumentJobStatus.PartiallySucceeded or DocumentJobStatus.Failed or DocumentJobStatus.Canceled)
        {
            throw new ConflictException($"Document job '{Id.Value}' is already in terminal state '{Status}'.");
        }

        CancelRequested = true;
        if (Status == DocumentJobStatus.Queued)
        {
            Status = DocumentJobStatus.Canceled;
            LeaseOwner = null;
            LeaseExpiresAt = null;
            CompletedAt = now;
        }

        SetUpdated(now);
    }

    public void MarkCanceled(DateTimeOffset now)
    {
        CancelRequested = true;
        Status = DocumentJobStatus.Canceled;
        LeaseOwner = null;
        LeaseExpiresAt = null;
        CompletedAt = now;
        SetUpdated(now);
    }

    public void RecordItemSucceeded(int itemIndex, Guid documentId, int renderDurationMs, DateTimeOffset now)
    {
        var item = GetRequiredItem(itemIndex);
        item.MarkSucceeded(documentId, renderDurationMs, now);
        RecalculateCounters();
        SetUpdated(now);
    }

    public void RecordItemFailed(int itemIndex, string errorCode, string errorDetail, DateTimeOffset now) =>
        RecordItemFailed(itemIndex, errorCode, errorDetail, renderDurationMs: 0, now);

    public void RecordItemFailed(
        int itemIndex,
        string errorCode,
        string errorDetail,
        int renderDurationMs,
        DateTimeOffset now)
    {
        var item = GetRequiredItem(itemIndex);
        item.MarkFailed(errorCode, errorDetail, Math.Max(0, renderDurationMs), now);
        RecalculateCounters();
        SetUpdated(now);
    }

    public void Complete(string? archiveStorageKey, string? manifestStorageKey, DateTimeOffset now)
    {
        RecalculateCounters();
        ArchiveStorageKey = archiveStorageKey;
        ManifestStorageKey = manifestStorageKey;
        LeaseOwner = null;
        LeaseExpiresAt = null;
        CompletedAt = now;

        Status = DetermineCompletionStatus(SucceededCount, FailedCount);

        SetUpdated(now);

        if (Status == DocumentJobStatus.Failed)
        {
            var firstError = _items.FirstOrDefault(i => i.Status == DocumentJobItemStatus.Failed)?.ErrorCode
                ?? ErrorCodes.InternalError;
            AddDomainEvent(new DocumentJobFailedDomainEvent
            {
                JobId = Id.Value,
                TenantId = TenantId.Value,
                TotalCount = TotalCount,
                FailedCount = FailedCount,
                ErrorCode = firstError,
                OccurredAt = now,
            });
            return;
        }

        AddDomainEvent(new DocumentJobCompletedDomainEvent
        {
            JobId = Id.Value,
            TenantId = TenantId.Value,
            Status = Status.ToString(),
            TotalCount = TotalCount,
            SucceededCount = SucceededCount,
            FailedCount = FailedCount,
            ArchiveStorageKey = ArchiveStorageKey,
            OccurredAt = now,
        });
    }

    public void ScheduleTransientRetry(DateTimeOffset nextAvailableAt, string errorCode, DateTimeOffset now)
    {
        if (AttemptCount >= MaxAttempts)
        {
            FailPermanently(errorCode, now);
            return;
        }

        Status = DocumentJobStatus.Queued;
        NextAvailableAt = nextAvailableAt;
        LeaseOwner = null;
        LeaseExpiresAt = null;
        SetUpdated(now);
    }

    public void FailPermanently(string errorCode, DateTimeOffset now)
    {
        RecalculateCounters();
        Status = DocumentJobStatus.Failed;
        LeaseOwner = null;
        LeaseExpiresAt = null;
        CompletedAt = now;
        SetUpdated(now);

        AddDomainEvent(new DocumentJobFailedDomainEvent
        {
            JobId = Id.Value,
            TenantId = TenantId.Value,
            TotalCount = TotalCount,
            FailedCount = FailedCount > 0 ? FailedCount : TotalCount - SucceededCount,
            ErrorCode = string.IsNullOrWhiteSpace(errorCode) ? ErrorCodes.InternalError : errorCode,
            OccurredAt = now,
        });
    }

    public void RequeueFailedItemsForRetry(DateTimeOffset now)
    {
        if (Status is not (DocumentJobStatus.Failed or DocumentJobStatus.PartiallySucceeded))
        {
            throw new ConflictException(
                $"Only Failed or PartiallySucceeded jobs can be retried (current status: '{Status}').");
        }

        var failedItems = _items.Where(i => i.Status == DocumentJobItemStatus.Failed).ToList();
        if (failedItems.Count == 0 && _items.All(i => i.Status == DocumentJobItemStatus.Succeeded))
        {
            throw new ConflictException($"Document job '{Id.Value}' has no failed items to retry.");
        }

        foreach (var failed in failedItems)
        {
            failed.ResetForRetry(now);
        }

        RecalculateCounters();
        Status = DocumentJobStatus.Queued;
        ArchiveStorageKey = null;
        ManifestStorageKey = null;
        CancelRequested = false;
        AttemptCount = 0;
        NextAvailableAt = now;
        LeaseOwner = null;
        LeaseExpiresAt = null;
        CompletedAt = null;
        SetUpdated(now);
    }

    private static DocumentJobStatus DetermineCompletionStatus(int succeededCount, int failedCount)
    {
        if (failedCount == 0)
        {
            return DocumentJobStatus.Succeeded;
        }

        return succeededCount > 0 ? DocumentJobStatus.PartiallySucceeded : DocumentJobStatus.Failed;
    }

    private DocumentJobItem GetRequiredItem(int itemIndex) =>
        _items.SingleOrDefault(i => i.ItemIndex == itemIndex)
        ?? throw NotFoundException.For<DocumentJobItem>(itemIndex);

    private void RecalculateCounters()
    {
        SucceededCount = _items.Count(i => i.Status == DocumentJobItemStatus.Succeeded);
        FailedCount = _items.Count(i => i.Status == DocumentJobItemStatus.Failed);
    }
}
