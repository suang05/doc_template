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
    public async Task<int> PurgeGlobalOutboxAsync(CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        return await conn.ExecuteAsync(new CommandDefinition(RetentionPurgeQueries.PurgeProcessedOutboxSql, cancellationToken: ct));
    }

    public async Task<int> PurgeTenantExpiredRecordsAsync(TenantRetentionPolicy policy, DateTimeOffset now, CancellationToken ct)
    {
        var cutoff = now.AddDays(-Math.Max(1, policy.RetentionDays));
        var keysToDelete = new List<string>();
        int purged;

        await using (var conn = await dataSource.OpenConnectionAsync(ct))
        await using (var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct))
        {
            await conn.ExecuteAsync(
                new CommandDefinition(RetentionPurgeQueries.SetLocalTenantSql, new { Tid = policy.TenantId.ToString("D") }, tx, cancellationToken: ct));

            purged = await conn.ExecuteAsync(new CommandDefinition(RetentionPurgeQueries.PurgeTenantIdempotencySql, transaction: tx, cancellationToken: ct));
            purged += await PurgeExpiredLogsAsync(conn, tx, cutoff, keysToDelete, ct);
            purged += await PurgeExpiredDocumentsAsync(conn, tx, cutoff, keysToDelete, ct);
            purged += await PurgeExpiredJobsAsync(conn, tx, cutoff, keysToDelete, ct);

            await tx.CommitAsync(ct);
        }

        await DeleteStorageObjectsBestEffortAsync(keysToDelete, ct);
        return purged;
    }

    private static async Task<int> PurgeExpiredLogsAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        DateTimeOffset cutoff,
        List<string> keysToDelete,
        CancellationToken ct)
    {
        var expiredLogs = (await conn.QueryAsync<ExpiredLogRow>(
            new CommandDefinition(RetentionPurgeQueries.SelectExpiredLogsSql, new { Cutoff = cutoff }, tx, cancellationToken: ct))).ToList();
        if (expiredLogs.Count == 0)
        {
            return 0;
        }

        keysToDelete.AddRange(expiredLogs.Select(x => x.StorageKey).Where(k => !string.IsNullOrWhiteSpace(k))!);
        var ids = expiredLogs.Select(x => x.Id).ToArray();
        return await conn.ExecuteAsync(new CommandDefinition(RetentionPurgeQueries.DeleteLogsByIdsSql, new { Ids = ids }, tx, cancellationToken: ct));
    }

    private static async Task<int> PurgeExpiredDocumentsAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        DateTimeOffset cutoff,
        List<string> keysToDelete,
        CancellationToken ct)
    {
        var expiredDocIds = (await conn.QueryAsync<Guid>(
            new CommandDefinition(RetentionPurgeQueries.SelectExpiredDocumentIdsSql, new { Cutoff = cutoff }, tx, cancellationToken: ct))).ToArray();
        if (expiredDocIds.Length == 0)
        {
            return 0;
        }

        var versionKeys = await conn.QueryAsync<string>(
            new CommandDefinition(RetentionPurgeQueries.SelectDocumentVersionKeysSql, new { Ids = expiredDocIds }, tx, cancellationToken: ct));
        keysToDelete.AddRange(versionKeys.Where(k => !string.IsNullOrWhiteSpace(k)));
        return await conn.ExecuteAsync(new CommandDefinition(RetentionPurgeQueries.DeleteDocumentsByIdsSql, new { Ids = expiredDocIds }, tx, cancellationToken: ct));
    }

    private static async Task<int> PurgeExpiredJobsAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        DateTimeOffset cutoff,
        List<string> keysToDelete,
        CancellationToken ct)
    {
        var expiredJobs = (await conn.QueryAsync<ExpiredJobRow>(
            new CommandDefinition(RetentionPurgeQueries.SelectExpiredJobsSql, new { Cutoff = cutoff }, tx, cancellationToken: ct))).ToList();
        if (expiredJobs.Count == 0)
        {
            return 0;
        }

        foreach (var job in expiredJobs)
        {
            if (!string.IsNullOrWhiteSpace(job.ArchiveKey))
            {
                keysToDelete.Add(job.ArchiveKey);
            }

            if (!string.IsNullOrWhiteSpace(job.ManifestKey))
            {
                keysToDelete.Add(job.ManifestKey);
            }
        }

        var ids = expiredJobs.Select(x => x.Id).ToArray();
        return await conn.ExecuteAsync(new CommandDefinition(RetentionPurgeQueries.DeleteJobsByIdsSql, new { Ids = ids }, tx, cancellationToken: ct));
    }

    private async Task DeleteStorageObjectsBestEffortAsync(List<string> keys, CancellationToken ct)
    {
        foreach (var key in keys)
        {
            try
            {
                await storagePort.DeleteAsync(key, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                MessagingLogEvents.RetentionStorageCleanupFailed(logger, key, ex);
            }
        }
    }

    private sealed record ExpiredLogRow(Guid Id, string? StorageKey);

    private sealed record ExpiredJobRow(Guid Id, string? ArchiveKey, string? ManifestKey);
}
