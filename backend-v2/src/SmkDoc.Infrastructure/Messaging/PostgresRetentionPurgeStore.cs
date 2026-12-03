using System.Data;
using Dapper;
using Microsoft.Extensions.Logging;
using Npgsql;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Tenancy.Abstractions;

namespace SmkDoc.Infrastructure.Messaging;

public sealed class PostgresRetentionPurgeStore(
    NpgsqlDataSource dataSource,
    IStoragePort storagePort,
    ILogger<PostgresRetentionPurgeStore> logger)
{
    private const string PurgeProcessedOutboxSql =
        """
        DELETE FROM outbox_messages
        WHERE id IN (
            SELECT id FROM outbox_messages
            WHERE processed_at IS NOT NULL AND processed_at < NOW() - interval '7 days'
            LIMIT 500
        );
        """;

    private const string SetLocalTenantSql =
        "SELECT set_config('app.current_tenant_id', @Tid, true), set_config('app.is_control_plane', 'false', true);";

    private const string PurgeTenantIdempotencySql =
        "DELETE FROM idempotency_records WHERE expires_at < NOW();";

    private const string SelectExpiredLogPayloadsSql =
        """
        SELECT id AS Id, payload_storage_key AS StorageKey
        FROM generation_logs
        WHERE created_at < @Cutoff
        LIMIT 200;
        """;

    private const string DeleteLogsByIdsSql =
        "DELETE FROM generation_logs WHERE id = ANY(@Ids);";

    public async Task<int> PurgeGlobalOutboxAsync(CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        return await conn.ExecuteAsync(new CommandDefinition(PurgeProcessedOutboxSql, cancellationToken: ct));
    }

    public async Task<int> PurgeTenantExpiredRecordsAsync(TenantRetentionPolicy policy, DateTimeOffset now, CancellationToken ct)
    {
        var cutoff = now.AddDays(-Math.Max(1, policy.RetentionDays));
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await conn.ExecuteAsync(
            new CommandDefinition(SetLocalTenantSql, new { Tid = policy.TenantId.ToString("D") }, tx, cancellationToken: ct));

        var purged = await conn.ExecuteAsync(new CommandDefinition(PurgeTenantIdempotencySql, transaction: tx, cancellationToken: ct));

        var expiredLogs = (await conn.QueryAsync<ExpiredObjectRow>(
            new CommandDefinition(SelectExpiredLogPayloadsSql, new { Cutoff = cutoff }, tx, cancellationToken: ct))).ToList();

        if (expiredLogs.Count > 0)
        {
            var ids = expiredLogs.Select(x => x.Id).ToArray();
            purged += await conn.ExecuteAsync(new CommandDefinition(DeleteLogsByIdsSql, new { Ids = ids }, tx, cancellationToken: ct));
        }

        await tx.CommitAsync(ct);

        foreach (var storageKey in expiredLogs.Select(r => r.StorageKey).Where(k => !string.IsNullOrWhiteSpace(k)))
        {
            try
            {
                await storagePort.DeleteAsync(storageKey!, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                MessagingLogEvents.RetentionStorageCleanupFailed(logger, storageKey!, ex);
            }
        }

        return purged;
    }

    private sealed record ExpiredObjectRow(Guid Id, string? StorageKey);
}
