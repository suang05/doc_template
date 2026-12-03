using System.Data;
using Dapper;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Domain.Rendering;
using SmkDoc.Infrastructure.Persistence.Repositories;

namespace SmkDoc.Infrastructure.Persistence.ReadModels;

public sealed class RenderingReadModel(
    AppDbContext dbContext,
    NpgsqlDataSource dataSource,
    ITenantContext tenantContext)
    : IDocumentReadModel, IDocumentJobReadModel, IGenerationLogReadModel
{
    private const string SetLocalRlsSql =
        "SELECT set_config('app.current_tenant_id', @Tid, true), set_config('app.is_control_plane', @IsCtrl, true);";

    private const string ListJobsSql =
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

    private const string ListLogsSql =
        """
        SELECT
            id AS Id, document_id AS DocumentId, document_job_id AS DocumentJobId,
            template_slug AS TemplateSlug, template_version_number AS TemplateVersionNumber,
            pipeline AS Pipeline, output_format AS OutputFormat, status AS Status,
            caller_identity AS CallerIdentity, payload_sha256hex AS PayloadSha256Hex,
            payload_size_bytes AS PayloadSizeBytes, (payload_storage_key IS NOT NULL) AS IsPayloadExternalized,
            render_duration_ms AS RenderDurationMs, error_code AS ErrorCode, created_at AS CreatedAt
        FROM generation_logs
        WHERE (@TemplateSlug::text IS NULL OR template_slug = @TemplateSlug)
          AND (@Status::text IS NULL OR status = @Status)
          AND (@HasCursor = false OR (created_at, id) < (@CursorCreatedAt, @CursorId))
        ORDER BY created_at DESC, id DESC
        LIMIT @Take;
        """;

    async Task<DocumentDto?> IDocumentReadModel.FindByIdAsync(Guid documentId, CancellationToken ct)
    {
        var id = (DocumentId)documentId;
        var entity = await RlsQueryRunner.RunAsync(
            dbContext,
            () => dbContext.Documents.AsNoTracking().Include(d => d.Versions).SingleOrDefaultAsync(d => d.Id == id, ct),
            ct);

        return entity?.ToDto();
    }

    public Task<IReadOnlyList<DocumentVersionDto>?> ListVersionsAsync(Guid documentId, CancellationToken ct) =>
        RlsQueryRunner.RunAsync<IReadOnlyList<DocumentVersionDto>?>(
            dbContext,
            async () =>
            {
                var id = (DocumentId)documentId;
                if (!await dbContext.Documents.AsNoTracking().AnyAsync(d => d.Id == id, ct))
                {
                    return null;
                }

                return await dbContext.DocumentVersions
                    .AsNoTracking()
                    .Where(v => v.DocumentId == id)
                    .OrderByDescending(v => v.VersionNumber)
                    .Select(v => new DocumentVersionDto
                    {
                        Id = v.Id,
                        VersionNumber = v.VersionNumber,
                        TemplateVersionNumber = v.TemplateVersionNumber,
                        OutputFormat = v.OutputFormat.ToString(),
                        FileSizeBytes = v.FileSizeBytes,
                        Sha256Hex = v.Sha256Hex.Value,
                        CreatedAt = v.CreatedAt,
                    })
                    .ToListAsync(ct);
            },
            ct);

    public async Task<DocumentDownloadTarget?> FindDownloadTargetAsync(Guid documentId, int? versionNumber, CancellationToken ct)
    {
        var id = (DocumentId)documentId;
        var doc = await RlsQueryRunner.RunAsync(
            dbContext,
            () => dbContext.Documents.AsNoTracking().Include(d => d.Versions).SingleOrDefaultAsync(d => d.Id == id, ct),
            ct);

        if (doc is null)
        {
            return null;
        }

        var targetVersionNum = versionNumber ?? doc.LatestVersionNumber;
        var version = doc.Versions.SingleOrDefault(v => v.VersionNumber == targetVersionNum);
        if (version is null)
        {
            return null;
        }

        return new DocumentDownloadTarget
        {
            DocumentId = doc.Id.Value,
            DocumentRef = doc.DocumentRef,
            VersionNumber = version.VersionNumber,
            OutputFormat = version.OutputFormat.ToString(),
            StorageKey = version.StorageKey,
            FileSizeBytes = version.FileSizeBytes,
            Sha256Hex = version.Sha256Hex.Value,
        };
    }

    public async Task<CursorPagedResult<DocumentJobSummaryDto>> ListAsync(
        string? cursor,
        int limit,
        string? status,
        CancellationToken ct)
    {
        var safeLimit = Math.Clamp(limit, 1, 100);
        var hasCursor = RenderingCursorCodec.TryDecodeCursor(cursor, out var cursorCreatedAt, out var cursorId);
        var normalizedStatus = RenderingCursorCodec.NormalizeJobStatusFilter(status);

        var rows = await QueryWithRlsAsync<DocumentJobSummaryDto>(
            ListJobsSql,
            new
            {
                Status = normalizedStatus,
                HasCursor = hasCursor,
                CursorCreatedAt = hasCursor ? cursorCreatedAt : DateTimeOffset.UnixEpoch,
                CursorId = cursorId,
                Take = safeLimit + 1,
            },
            ct);

        var hasMore = rows.Count > safeLimit;
        var items = hasMore ? rows[..safeLimit] : rows;
        var nextCursor = hasMore && items.Count > 0 ? RenderingCursorCodec.EncodeCursor(items[^1].CreatedAt, items[^1].Id) : null;
        return new CursorPagedResult<DocumentJobSummaryDto>(items, nextCursor, safeLimit, hasMore);
    }

    async Task<DocumentJobDetailDto?> IDocumentJobReadModel.FindByIdAsync(Guid jobId, CancellationToken ct)
    {
        var id = (DocumentJobId)jobId;
        var job = await RlsQueryRunner.RunAsync(
            dbContext,
            () => dbContext.DocumentJobs.AsNoTracking().Include(j => j.Items).SingleOrDefaultAsync(j => j.Id == id, ct),
            ct);

        return job is null ? null : RenderingCursorCodec.MapJobDetail(job);
    }

    public Task<string?> FindArchiveStorageKeyAsync(Guid jobId, CancellationToken ct)
    {
        var id = (DocumentJobId)jobId;
        return RlsQueryRunner.RunAsync(
            dbContext,
            () => dbContext.DocumentJobs.AsNoTracking().Where(j => j.Id == id).Select(j => j.ArchiveStorageKey).SingleOrDefaultAsync(ct),
            ct);
    }

    public async Task<CursorPagedResult<GenerationLogSummaryDto>> ListAsync(
        string? cursor,
        int limit,
        string? templateSlug,
        string? status,
        CancellationToken ct)
    {
        var safeLimit = Math.Clamp(limit, 1, 100);
        var hasCursor = RenderingCursorCodec.TryDecodeCursor(cursor, out var cursorCreatedAt, out var cursorId);
        var normalizedSlug = string.IsNullOrWhiteSpace(templateSlug) ? null : templateSlug.Trim().ToLowerInvariant();
        var normalizedStatus = RenderingCursorCodec.NormalizeLogStatusFilter(status);

        var rows = await QueryWithRlsAsync<GenerationLogSummaryDto>(
            ListLogsSql,
            new
            {
                TemplateSlug = normalizedSlug,
                Status = normalizedStatus,
                HasCursor = hasCursor,
                CursorCreatedAt = hasCursor ? cursorCreatedAt : DateTimeOffset.UnixEpoch,
                CursorId = cursorId,
                Take = safeLimit + 1,
            },
            ct);

        var hasMore = rows.Count > safeLimit;
        var items = hasMore ? rows[..safeLimit] : rows;
        var nextCursor = hasMore && items.Count > 0 ? RenderingCursorCodec.EncodeCursor(items[^1].CreatedAt, items[^1].Id) : null;
        return new CursorPagedResult<GenerationLogSummaryDto>(items, nextCursor, safeLimit, hasMore);
    }

    public Task<GenerationLogPayloadRecord?> FindPayloadRecordAsync(Guid logId, CancellationToken ct)
    {
        var id = (GenerationLogId)logId;
        return RlsQueryRunner.RunAsync(
            dbContext,
            () => dbContext.GenerationLogs
                .AsNoTracking()
                .Where(l => l.Id == id)
                .Select(l => new GenerationLogPayloadRecord
                {
                    LogId = l.Id.Value,
                    PayloadSha256Hex = l.PayloadSha256Hex.Value,
                    PayloadSizeBytes = l.PayloadSizeBytes,
                    PayloadInlineJson = l.PayloadInlineJson,
                    PayloadStorageKey = l.PayloadStorageKey,
                })
                .SingleOrDefaultAsync(ct),
            ct);
    }

    private async Task<List<T>> QueryWithRlsAsync<T>(string sql, object parameters, CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await conn.ExecuteAsync(
            new CommandDefinition(
                SetLocalRlsSql,
                new
                {
                    Tid = tenantContext.TryGetTenantId()?.Value.ToString("D") ?? string.Empty,
                    IsCtrl = tenantContext.IsControlPlane ? "true" : "false",
                },
                tx,
                cancellationToken: ct));

        var rows = (await conn.QueryAsync<T>(new CommandDefinition(sql, parameters, tx, cancellationToken: ct))).ToList();
        await tx.CommitAsync(ct);
        return rows;
    }
}
