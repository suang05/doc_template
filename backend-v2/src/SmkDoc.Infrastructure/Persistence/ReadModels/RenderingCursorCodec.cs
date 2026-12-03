using System.Globalization;
using System.Text;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Infrastructure.Persistence.ReadModels;

internal static class RenderingCursorCodec
{
    public static DocumentJobDetailDto MapJobDetail(DocumentJob job) =>
        new()
        {
            Id = job.Id.Value,
            TemplateId = job.TemplateId,
            TemplateVersionNumber = job.TemplateVersionNumber,
            OutputFormat = job.OutputFormat.ToString(),
            Status = job.Status.ToString(),
            TotalCount = job.TotalCount,
            SucceededCount = job.SucceededCount,
            FailedCount = job.FailedCount,
            BundleAsZip = job.BundleAsZip,
            HasArchive = !string.IsNullOrWhiteSpace(job.ArchiveStorageKey),
            CancelRequested = job.CancelRequested,
            AttemptCount = job.AttemptCount,
            Items = [.. job.Items.OrderBy(i => i.ItemIndex).Select(i => new DocumentJobItemDto
            {
                Id = i.Id,
                ItemIndex = i.ItemIndex,
                DocumentRef = i.DocumentRef,
                Status = i.Status.ToString(),
                DocumentId = i.DocumentId,
                ErrorCode = i.ErrorCode,
                ErrorDetail = i.ErrorDetail,
                RenderDurationMs = i.RenderDurationMs,
            })],
            Version = job.Version,
            CreatedAt = job.CreatedAt,
            UpdatedAt = job.UpdatedAt,
            CompletedAt = job.CompletedAt,
        };

    public static string? NormalizeJobStatusFilter(string? raw) =>
        !string.IsNullOrWhiteSpace(raw) && Enum.TryParse<DocumentJobStatus>(raw, ignoreCase: true, out var s) && s != DocumentJobStatus.None
            ? s.ToString()
            : null;

    public static string? NormalizeLogStatusFilter(string? raw) =>
        !string.IsNullOrWhiteSpace(raw) && Enum.TryParse<GenerationLogStatus>(raw, ignoreCase: true, out var s) && s != GenerationLogStatus.None
            ? s.ToString()
            : null;

    public static string EncodeCursor(DateTimeOffset createdAt, Guid id) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{createdAt.UtcTicks}_{id:N}")));

    public static bool TryDecodeCursor(string? cursor, out DateTimeOffset createdAt, out Guid id)
    {
        createdAt = default;
        id = Guid.Empty;
        if (string.IsNullOrWhiteSpace(cursor))
        {
            return false;
        }

        try
        {
            var parts = Encoding.UTF8.GetString(Convert.FromBase64String(cursor)).Split('_');
            if (parts.Length != 2
                || !long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var ticks)
                || !Guid.TryParseExact(parts[1], "N", out id))
            {
                return false;
            }

            createdAt = new DateTimeOffset(ticks, TimeSpan.Zero);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
