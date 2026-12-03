using System.Diagnostics;
using MySqlConnector;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Integration;
using SmkDoc.Infrastructure.Security;

namespace SmkDoc.Infrastructure.ExternalData;

public sealed class MySqlDriverStrategy(ISqlQueryGuard sqlQueryGuard) : ISqlDriverStrategy
{
    public DatabaseProvider Provider => DatabaseProvider.MySql;

    public (string Host, int Port) ExtractHostAndPort(string plainConnectionString)
    {
        MySqlConnectionStringBuilder csb;
        try
        {
            csb = new MySqlConnectionStringBuilder(plainConnectionString);
        }
        catch (ArgumentException)
        {
            throw DomainValidationException.InvalidFormat("connectionString", "Malformed MySQL connection string.");
        }

        var host = (csb.Server ?? string.Empty).Trim();
        var port = csb.Port > 0 ? (int)csb.Port : 3306;
        if (string.IsNullOrWhiteSpace(host) || port is <= 0 or > 65535)
        {
            throw DomainValidationException.InvalidFormat("connectionString", "MySQL connection string requires a valid Server and Port.");
        }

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
            await using var conn = new MySqlConnection(BuildPinnedConnectionString(plainConnectionString, endpoint));
            await conn.OpenAsync(ct);
            await using (var roCmd = new MySqlCommand("START TRANSACTION READ ONLY;", conn) { CommandTimeout = 5 })
            {
                await roCmd.ExecuteNonQueryAsync(ct);
            }

            await using var probe = new MySqlCommand("SELECT VERSION();", conn) { CommandTimeout = 5 };
            var version = (await probe.ExecuteScalarAsync(ct))?.ToString();

            await using (var commitCmd = new MySqlCommand("COMMIT;", conn) { CommandTimeout = 5 })
            {
                await commitCmd.ExecuteNonQueryAsync(ct);
            }

            return new ConnectivityCheckDto
            {
                Reachable = true,
                LatencyMs = sw.ElapsedMilliseconds,
                ServerVersion = version,
                ReadOnlyVerified = true,
            };
        }
        catch (MySqlException ex)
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

        await using var conn = new MySqlConnection(BuildPinnedConnectionString(input.PlainConnectionString, input.Endpoint));
        await conn.OpenAsync(ct);

        await using (var roCmd = new MySqlCommand("START TRANSACTION READ ONLY;", conn) { CommandTimeout = 5 })
        {
            await roCmd.ExecuteNonQueryAsync(ct);
        }

        try
        {
            await using var cmd = new MySqlCommand(input.Sql, conn) { CommandTimeout = 15 };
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

                    var row = new Dictionary<string, object?>(reader.FieldCount, StringComparer.Ordinal);
                    for (var i = 0; i < reader.FieldCount; i++)
                    {
                        row[reader.GetName(i)] = await reader.IsDBNullAsync(i, ct) ? null : reader.GetValue(i);
                    }

                    rows.Add(row);
                }
            }

            return new DatasetExecutionResult(rows);
        }
        finally
        {
            await using var rollback = new MySqlCommand("ROLLBACK;", conn) { CommandTimeout = 5 };
            await rollback.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    private static string BuildPinnedConnectionString(string plainConnectionString, ValidatedEndpoint endpoint)
    {
        var csb = new MySqlConnectionStringBuilder(plainConnectionString)
        {
            Server = endpoint.PinnedIp.ToString(),
            Port = (uint)endpoint.Port,
            Pooling = false,
            ConnectionTimeout = 5,
            DefaultCommandTimeout = 15,
        };
        return csb.ConnectionString;
    }
}
