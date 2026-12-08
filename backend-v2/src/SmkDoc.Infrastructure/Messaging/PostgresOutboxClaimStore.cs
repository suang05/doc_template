using Dapper;
using Npgsql;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Common.Models;

namespace SmkDoc.Infrastructure.Messaging;

public sealed class PostgresOutboxClaimStore(NpgsqlDataSource dataSource) : IOutboxClaimStore
{
    private const int MaxAttempts = 5;

    private const string ClaimBatchSql =
        """
        WITH due AS (
            SELECT id FROM outbox_messages
            WHERE processed_at IS NULL
              AND next_available_at <= NOW()
            ORDER BY occurred_at ASC
            FOR UPDATE SKIP LOCKED
            LIMIT @BatchSize
        )
        UPDATE outbox_messages m
        SET next_available_at = NOW() + interval '60 seconds'
        FROM due
        WHERE m.id = due.id
        RETURNING
            m.id AS Id,
            m.tenant_id AS TenantId,
            m.event_type AS EventType,
            m.payload_json::text AS PayloadJson,
            m.trace_id AS TraceId,
            m.attempt_count AS AttemptCount;
        """;

    private const string MarkProcessedSql =
        """
        UPDATE outbox_messages
        SET processed_at = NOW(), error = NULL
        WHERE id = @Id;
        """;

    private const string RecordFailureSql =
        """
        UPDATE outbox_messages
        SET attempt_count = attempt_count + 1,
            error = @Error,
            next_available_at = @NextAvailableAt,
            processed_at = CASE WHEN attempt_count + 1 >= @MaxAttempts THEN NOW() ELSE NULL END
        WHERE id = @Id;
        """;

    public async Task<IReadOnlyList<OutboxClaimRecord>> ClaimDueBatchAsync(int batchSize, CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        var rows = await conn.QueryAsync<OutboxClaimRecord>(
            new CommandDefinition(ClaimBatchSql, new { BatchSize = Math.Clamp(batchSize, 1, 100) }, cancellationToken: ct));
        return [.. rows];
    }

    public async Task MarkProcessedAsync(Guid id, CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(new CommandDefinition(MarkProcessedSql, new { Id = id }, cancellationToken: ct));
    }

    public async Task RecordFailureAsync(Guid id, int currentAttempts, string errorMessage, DateTimeOffset now, CancellationToken ct)
    {
        var backoffMinutes = currentAttempts switch
        {
            <= 0 => 1,
            1 => 5,
            _ => 30,
        };

        var safeError = errorMessage.Length > 1000 ? errorMessage[..1000] : errorMessage;
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(
            new CommandDefinition(
                RecordFailureSql,
                new
                {
                    Id = id,
                    Error = safeError,
                    NextAvailableAt = now.AddMinutes(backoffMinutes),
                    MaxAttempts,
                },
                cancellationToken: ct));
    }
}
