using System.Data;
using System.Diagnostics;
using Npgsql;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Integration;

namespace SmkDoc.Infrastructure.Integration;

public sealed class PostgreSqlDriverStrategy(ISqlQueryGuard sqlQueryGuard) : ISqlDriverStrategy
{
    public DatabaseProvider Provider => DatabaseProvider.PostgreSql;

    public (string Host, int Port) ExtractHostAndPort(string plainConnectionString)
    {
        var csb = new NpgsqlConnectionStringBuilder(plainConnectionString);
        var host = csb.Host ?? string.Empty;
        var port = csb.Port > 0 ? csb.Port : 5432;
        return (host, port);
    }

    public async Task<ConnectivityCheckDto> TestConnectivityAsync(
        string plainConnectionString,
        ValidatedEndpoint endpoint,
        CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            await using var conn = new NpgsqlConnection(BuildPinnedConnectionString(plainConnectionString, endpoint));
            await conn.OpenAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            await using (var roCmd = new NpgsqlCommand("SET TRANSACTION READ ONLY;", conn, tx) { CommandTimeout = 5 })
            {
                await roCmd.ExecuteNonQueryAsync(ct);
            }

            await using var probe = new NpgsqlCommand("SELECT version();", conn, tx) { CommandTimeout = 5 };
            var version = (await probe.ExecuteScalarAsync(ct))?.ToString();
            await tx.CommitAsync(ct);

            return new ConnectivityCheckDto
            {
                Reachable = true,
                LatencyMs = sw.ElapsedMilliseconds,
                ServerVersion = version,
                ReadOnlyVerified = true,
            };
        }
        catch (NpgsqlException ex)
        {
            return new ConnectivityCheckDto
            {
                Reachable = false,
                LatencyMs = sw.ElapsedMilliseconds,
                ReadOnlyVerified = false,
                ErrorCode = ErrorCodes.ExternalServiceUnavailable,
                Message = ex.Message,
            };
        }
    }

    public async Task<DatasetExecutionResult> ExecuteReadOnlyAsync(SqlQueryExecutionInput input, CancellationToken ct)
    {
        sqlQueryGuard.EnsureReadOnlySelect(input.Sql);

        await using var conn = new NpgsqlConnection(BuildPinnedConnectionString(input.PlainConnectionString, input.Endpoint));
        await conn.OpenAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        await using (var roCmd = new NpgsqlCommand("SET TRANSACTION READ ONLY;", conn, tx) { CommandTimeout = 5 })
        {
            await roCmd.ExecuteNonQueryAsync(ct);
        }

        await using var cmd = new NpgsqlCommand(input.Sql, conn, tx) { CommandTimeout = 15 };
        foreach (var (name, value) in input.Parameters)
        {
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                if (rows.Count >= input.MaxRows)
                {
                    throw new DomainValidationException(
                        $"Dataset query exceeded the maximum limit of {input.MaxRows} rows.",
                        ErrorCodes.DatasetRowLimitExceeded);
                }

                rows.Add(ReadCurrentRow(reader));
            }
        }

        await tx.CommitAsync(ct);
        return new DatasetExecutionResult(rows);
    }

    private static string BuildPinnedConnectionString(string plainConnectionString, ValidatedEndpoint endpoint)
    {
        var csb = new NpgsqlConnectionStringBuilder(plainConnectionString)
        {
            Host = endpoint.PinnedIp.ToString(),
            Port = endpoint.Port,
            Pooling = false,
            Timeout = 5,
            CommandTimeout = 15,
        };
        return csb.ConnectionString;
    }

    private static Dictionary<string, object?> ReadCurrentRow(NpgsqlDataReader reader)
    {
        var row = new Dictionary<string, object?>(reader.FieldCount, StringComparer.Ordinal);
        for (var i = 0; i < reader.FieldCount; i++)
        {
            row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
        }

        return row;
    }
}
