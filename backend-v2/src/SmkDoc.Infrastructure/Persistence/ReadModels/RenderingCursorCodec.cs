using System.Globalization;
using System.Text;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Infrastructure.Persistence.ReadModels;

internal static class RenderingCursorCodec
{
    public const string SetLocalRlsSql =
        "SELECT set_config('app.current_tenant_id', @Tid, true), set_config('app.is_control_plane', @IsCtrl, true);";

    public const string ListJobsSql =
        """
        SELECT
            id AS Id, template_id AS TemplateId, template_version_number AS TemplateVersionNumber,
            output_format AS OutputFormat, status AS Status, total_count AS TotalCount,
            succeeded_count AS SucceededCount, failed_count AS FailedCount,
            bundle_as_zip AS BundleAsZip, cancel_requested AS CancelRequested,
            created_at AS CreatedAt, completed_at AS CompletedAt
        FROM document_jobs
        WHERE (@Status::text IS NULL OR status = @Status)
          AND (@HasCursor = false OR (created_at, id) < (@CursorCreatedAt, @CursorId))
        ORDER BY created_at DESC, id DESC
        LIMIT @Take;
        """;

    public const string ListLogsSql =
        """
        SELECT
            id AS Id, document_id AS DocumentId, document_job_id AS DocumentJobId,
            template_slug AS TemplateSlug, template_version_number AS TemplateVersionNumber,
            pipeline AS Pipeline, output_format AS OutputFormat, status AS Status,
            caller_identity AS CallerIdentity, payload_sha256_hex AS PayloadSha256Hex,
            payload_size_bytes AS PayloadSizeBytes, (payload_storage_key IS NOT NULL) AS IsPayloadExternalized,
            render_duration_ms AS RenderDurationMs, error_code AS ErrorCode, created_at AS CreatedAt
        FROM generation_logs
        WHERE (@TemplateSlug::text IS NULL OR template_slug = @TemplateSlug)
          AND (@Status::text IS NULL OR status = @Status)
          AND (@HasCursor = false OR (created_at, id) < (@CursorCreatedAt, @CursorId))
        ORDER BY created_at DESC, id DESC
        LIMIT @Take;
        """;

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
