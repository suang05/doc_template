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
    Task<DocumentDto?> IDocumentReadModel.FindByIdAsync(Guid documentId, CancellationToken ct)
    {
        var id = (DocumentId)documentId;
        return RlsQueryRunner.RunAsync(
            dbContext,
            () => dbContext.Documents
                .AsNoTracking()
                .Where(d => d.Id == id)
                .Select(d => new DocumentDto
                {
                    Id = d.Id.Value,
                    DocumentRef = d.DocumentRef,
                    TemplateId = d.TemplateId,
                    LatestVersionNumber = d.LatestVersionNumber,
                    Versions = d.Versions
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
                        .ToList(),
                    Version = d.Version,
                    CreatedAt = d.CreatedAt,
                    UpdatedAt = d.UpdatedAt,
                })
                .SingleOrDefaultAsync(ct),
            ct);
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

    public Task<DocumentDownloadTarget?> FindDownloadTargetAsync(Guid documentId, int? versionNumber, CancellationToken ct)
    {
        var id = (DocumentId)documentId;
        return RlsQueryRunner.RunAsync(
            dbContext,
            async () =>
            {
                var header = await dbContext.Documents
                    .AsNoTracking()
                    .Where(d => d.Id == id)
                    .Select(d => new { Id = d.Id.Value, d.DocumentRef, d.LatestVersionNumber })
                    .SingleOrDefaultAsync(ct);

                if (header is null)
                {
                    return null;
                }

                var targetVersionNum = versionNumber ?? header.LatestVersionNumber;
                return await dbContext.DocumentVersions
                    .AsNoTracking()
                    .Where(v => v.DocumentId == id && v.VersionNumber == targetVersionNum)
                    .Select(v => new DocumentDownloadTarget
                    {
                        DocumentId = header.Id,
                        DocumentRef = header.DocumentRef,
                        VersionNumber = v.VersionNumber,
                        OutputFormat = v.OutputFormat.ToString(),
                        StorageKey = v.StorageKey,
                        FileSizeBytes = v.FileSizeBytes,
                        Sha256Hex = v.Sha256Hex.Value,
                    })
                    .SingleOrDefaultAsync(ct);
            },
            ct);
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
            RenderingCursorCodec.ListJobsSql,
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

    Task<DocumentJobDetailDto?> IDocumentJobReadModel.FindByIdAsync(Guid jobId, CancellationToken ct)
    {
        var id = (DocumentJobId)jobId;
        return RlsQueryRunner.RunAsync(
            dbContext,
            () => dbContext.DocumentJobs
                .AsNoTracking()
                .Where(j => j.Id == id)
                .Select(j => new DocumentJobDetailDto
                {
                    Id = j.Id.Value,
                    TemplateId = j.TemplateId,
                    TemplateVersionNumber = j.TemplateVersionNumber,
                    OutputFormat = j.OutputFormat.ToString(),
                    Status = j.Status.ToString(),
                    TotalCount = j.TotalCount,
                    SucceededCount = j.SucceededCount,
                    FailedCount = j.FailedCount,
                    BundleAsZip = j.BundleAsZip,
                    HasArchive = j.ArchiveStorageKey != null && j.ArchiveStorageKey != string.Empty,
                    CancelRequested = j.CancelRequested,
                    AttemptCount = j.AttemptCount,
                    Items = j.Items
                        .OrderBy(i => i.ItemIndex)
                        .Select(i => new DocumentJobItemDto
                        {
                            Id = i.Id,
                            ItemIndex = i.ItemIndex,
                            DocumentRef = i.DocumentRef,
                            Status = i.Status.ToString(),
                            DocumentId = i.DocumentId,
                            ErrorCode = i.ErrorCode,
                            ErrorDetail = i.ErrorDetail,
                            RenderDurationMs = i.RenderDurationMs,
                        })
                        .ToList(),
                    Version = j.Version,
                    CreatedAt = j.CreatedAt,
                    UpdatedAt = j.UpdatedAt,
                    CompletedAt = j.CompletedAt,
                })
                .SingleOrDefaultAsync(ct),
            ct);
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
            RenderingCursorCodec.ListLogsSql,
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
                RenderingCursorCodec.SetLocalRlsSql,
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
