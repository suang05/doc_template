using System.Data;
using Dapper;
using Npgsql;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Common.Models;
using SmkDoc.Domain.Common;

namespace SmkDoc.Infrastructure.Persistence.Idempotency;

public sealed class PostgresIdempotencyStore(
    NpgsqlDataSource dataSource,
    ITenantContext tenantContext,
    TimeProvider timeProvider) : IIdempotencyStore
{
    private const string SetLocalRlsSql =
        "SELECT set_config('app.current_tenant_id', @Tid, true), set_config('app.is_control_plane', 'false', true);";

    private const string AcquireSql =
        """
        INSERT INTO idempotency_records
            (id, tenant_id, credential_id, idempotency_key, payload_fingerprint, status, locked_until, created_at, expires_at)
        VALUES
            (@Id, @TenantId, @CredentialId, @Key, @Fingerprint, 'in_progress', @LockedUntil, @Now, @ExpiresAt)
        ON CONFLICT (tenant_id, credential_id, idempotency_key)
        DO UPDATE SET locked_until = EXCLUDED.locked_until
        WHERE idempotency_records.status = 'in_progress'
          AND idempotency_records.locked_until < @Now
          AND idempotency_records.payload_fingerprint = EXCLUDED.payload_fingerprint
        RETURNING
            id AS Id,
            status AS Status,
            payload_fingerprint AS PayloadFingerprint,
            response_json::text AS ResponseJson;
        """;

    private const string SelectExistingSql =
        """
        SELECT
            id AS Id,
            status AS Status,
            payload_fingerprint AS PayloadFingerprint,
            response_json::text AS ResponseJson
        FROM idempotency_records
        WHERE tenant_id = @TenantId
          AND credential_id = @CredentialId
          AND idempotency_key = @Key
        LIMIT 1;
        """;

    private const string ReleaseSql =
        """
        DELETE FROM idempotency_records
        WHERE id = @RecordId
          AND status = 'in_progress';
        """;

    private static readonly TimeSpan LeaseDuration = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan RetentionDuration = TimeSpan.FromHours(24);

    public async Task<IdempotencyLeaseResult> TryAcquireOrGetAsync(
        TenantId tenantId,
        string credentialId,
        string idempotencyKey,
        string payloadFingerprint,
        CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        await conn.ExecuteAsync(
            new CommandDefinition(SetLocalRlsSql, new { Tid = tenantId.Value.ToString("D") }, tx, cancellationToken: ct));

        var now = timeProvider.GetUtcNow();
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var acquiredRow = await conn.QuerySingleOrDefaultAsync<IdempotencyRow>(
                new CommandDefinition(
                    AcquireSql,
                    new
                    {
                        Id = Guid.CreateVersion7(),
                        TenantId = tenantId.Value,
                        CredentialId = credentialId,
                        Key = idempotencyKey,
                        Fingerprint = payloadFingerprint,
                        Now = now,
                        LockedUntil = now.Add(LeaseDuration),
                        ExpiresAt = now.Add(RetentionDuration),
                    },
                    tx,
                    cancellationToken: ct));

            if (acquiredRow is not null)
            {
                await tx.CommitAsync(ct);
                return MapRow(acquiredRow, acquired: true);
            }

            var existingRow = await conn.QuerySingleOrDefaultAsync<IdempotencyRow>(
                new CommandDefinition(
                    SelectExistingSql,
                    new { TenantId = tenantId.Value, CredentialId = credentialId, Key = idempotencyKey },
                    tx,
                    cancellationToken: ct));

            if (existingRow is not null)
            {
                await tx.CommitAsync(ct);
                return MapRow(existingRow, acquired: false);
            }
        }

        throw new InvalidOperationException(
            $"Unable to acquire or read idempotency record '{idempotencyKey}' after concurrent release retries.");
    }

    public async Task ReleaseInProgressAsync(Guid recordId, CancellationToken ct)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        await conn.ExecuteAsync(
            new CommandDefinition(SetLocalRlsSql, new { Tid = tenantId.Value.ToString("D") }, tx, cancellationToken: ct));

        await conn.ExecuteAsync(
            new CommandDefinition(ReleaseSql, new { RecordId = recordId }, tx, cancellationToken: ct));

        await tx.CommitAsync(ct);
    }

    private static IdempotencyLeaseResult MapRow(IdempotencyRow row, bool acquired) =>
        new()
        {
            Acquired = acquired,
            RecordId = row.Id,
            Status = string.Equals(row.Status, "completed", StringComparison.Ordinal)
                ? IdempotencyStatus.Completed
                : IdempotencyStatus.InProgress,
            PayloadFingerprint = row.PayloadFingerprint.Trim(),
            ResponseJson = row.ResponseJson,
        };

    private sealed record IdempotencyRow(Guid Id, string Status, string PayloadFingerprint, string? ResponseJson);
}
