using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Domain.Rendering;

public sealed class DocumentJobItem : Entity<Guid>, IMustHaveTenant
{
    private DocumentJobItem()
    {
        DocumentRef = string.Empty;
        VariablesJson = "{}";
    }

    public TenantId TenantId { get; private set; }

    public DocumentJobId DocumentJobId { get; private set; }

    public int ItemIndex { get; private set; }

    public string DocumentRef { get; private set; }

    public string VariablesJson { get; private set; }

    public DocumentJobItemStatus Status { get; private set; }

    public Guid? DocumentId { get; private set; }

    public string? ErrorCode { get; private set; }

    public string? ErrorDetail { get; private set; }

    public int? RenderDurationMs { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    internal static DocumentJobItem Create(
        TenantId tenantId,
        DocumentJobId jobId,
        DocumentJobItemSpec spec,
        DateTimeOffset now)
    {
        if (spec.ItemIndex < 0)
        {
            throw DomainValidationException.InvalidFormat(nameof(spec.ItemIndex), "Item index cannot be negative.");
        }

        var trimmedRef = spec.DocumentRef?.Trim();
        if (string.IsNullOrWhiteSpace(trimmedRef) || trimmedRef.Length > 150)
        {
            throw DomainValidationException.InvalidFormat(nameof(spec.DocumentRef), "Item document reference must be 1..150 characters.");
        }

        var item = new DocumentJobItem
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            DocumentJobId = jobId,
            ItemIndex = spec.ItemIndex,
            DocumentRef = trimmedRef,
            VariablesJson = string.IsNullOrWhiteSpace(spec.VariablesJson) ? "{}" : spec.VariablesJson,
            Status = DocumentJobItemStatus.Pending,
            UpdatedAt = now,
        };
        item.SetCreated(now);
        return item;
    }

    internal void MarkSucceeded(Guid documentId, int renderDurationMs, DateTimeOffset now)
    {
        Status = DocumentJobItemStatus.Succeeded;
        DocumentId = documentId;
        ErrorCode = null;
        ErrorDetail = null;
        RenderDurationMs = Math.Max(0, renderDurationMs);
        UpdatedAt = now;
    }

    internal void MarkFailed(string errorCode, string errorDetail, int renderDurationMs, DateTimeOffset now)
    {
        Status = DocumentJobItemStatus.Failed;
        ErrorCode = string.IsNullOrWhiteSpace(errorCode) ? ErrorCodes.InternalError : errorCode.Trim();
        ErrorDetail = errorDetail.Length > 1000 ? errorDetail[..1000] : errorDetail;
        RenderDurationMs = Math.Max(0, renderDurationMs);
        UpdatedAt = now;
    }

    internal void ResetForRetry(DateTimeOffset now)
    {
        Status = DocumentJobItemStatus.Pending;
        ErrorCode = null;
        ErrorDetail = null;
        RenderDurationMs = null;
        UpdatedAt = now;
    }
}
