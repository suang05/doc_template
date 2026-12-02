using System.Data;
using System.Globalization;
using System.Text;
using Dapper;
using Npgsql;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Tenancy.Abstractions;

namespace SmkDoc.Infrastructure.Persistence.ReadModels;

public sealed class AuditLogReadModel(
    NpgsqlDataSource dataSource,
    ITenantContext tenantContext) : IAuditLogReadModel
{
    private const string SetLocalRlsSql =
        "SELECT set_config('app.current_tenant_id', @Tid, true), set_config('app.is_control_plane', @IsCtrl, true);";

    private const string QuerySql =
        """
        SELECT
            id AS Id,
            tenant_id AS TenantId,
            actor_id AS ActorId,
            actor_type AS ActorType,
            caller_identity AS CallerIdentity,
            action AS Action,
            resource_type AS ResourceType,
            resource_id AS ResourceId,
            trace_id AS TraceId,
            metadata_json::text AS MetadataJson,
            created_at AS CreatedAt
        FROM audit_logs
        WHERE (@FilterTenantId::uuid IS NULL OR tenant_id = @FilterTenantId::uuid)
          AND (@HasCursor = false OR (created_at, id) < (@CursorCreatedAt, @CursorId))
        ORDER BY created_at DESC, id DESC
        LIMIT @Take;
        """;

    public async Task<CursorPagedResult<AuditLogDto>> ListCursorAsync(
        Guid? filterTenantId,
        string? cursor,
        int limit,
        CancellationToken ct)
    {
        var safeLimit = Math.Clamp(limit, 1, 100);
        var hasCursor = TryDecodeCursor(cursor, out var cursorCreatedAt, out var cursorId);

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

        var rows = (await conn.QueryAsync<AuditLogDto>(
            new CommandDefinition(
                QuerySql,
                new
                {
                    FilterTenantId = filterTenantId,
                    HasCursor = hasCursor,
                    CursorCreatedAt = hasCursor ? cursorCreatedAt : DateTimeOffset.UnixEpoch,
                    CursorId = cursorId,
                    Take = safeLimit + 1,
                },
                tx,
                cancellationToken: ct))).ToList();

        await tx.CommitAsync(ct);

        var hasMore = rows.Count > safeLimit;
        var items = hasMore ? rows[..safeLimit] : rows;
        var nextCursor = hasMore && items.Count > 0
            ? EncodeCursor(items[^1].CreatedAt, items[^1].Id)
            : null;

        return new CursorPagedResult<AuditLogDto>(items, nextCursor, safeLimit, hasMore);
    }

    private static string EncodeCursor(DateTimeOffset createdAt, Guid id)
    {
        var raw = string.Create(CultureInfo.InvariantCulture, $"{createdAt.UtcTicks}_{id:N}");
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(raw));
    }

    private static bool TryDecodeCursor(string? cursor, out DateTimeOffset createdAt, out Guid id)
    {
        createdAt = default;
        id = Guid.Empty;
        if (string.IsNullOrWhiteSpace(cursor))
        {
            return false;
        }

        try
        {
            var raw = Encoding.UTF8.GetString(Convert.FromBase64String(cursor));
            var parts = raw.Split('_');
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
