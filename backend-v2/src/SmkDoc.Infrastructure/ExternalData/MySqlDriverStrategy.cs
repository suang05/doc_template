using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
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
            await using var dataSource = BuildPinnedDataSource(plainConnectionString, endpoint);
            await using var conn = await dataSource.OpenConnectionAsync(ct);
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

        await using var dataSource = BuildPinnedDataSource(input.PlainConnectionString, input.Endpoint);
        await using var conn = await dataSource.OpenConnectionAsync(ct);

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

                    rows.Add(await ReadCurrentRowAsync(reader, ct));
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

    internal static MySqlDataSource BuildPinnedDataSource(string plainConnectionString, ValidatedEndpoint endpoint)
    {
        var csb = new MySqlConnectionStringBuilder(plainConnectionString);
        var originalSslMode = csb.SslMode;
        var hasHostnameToPin = !IPAddress.TryParse(endpoint.OriginalHost, out _);
        var enforcePinnedHostname = hasHostnameToPin
            && originalSslMode is MySqlSslMode.VerifyFull or MySqlSslMode.VerifyCA;

        csb.Server = endpoint.PinnedIp.ToString();
        csb.Port = (uint)endpoint.Port;
        csb.Pooling = false;
        csb.ConnectionTimeout = 5;
        csb.DefaultCommandTimeout = 15;

        if (enforcePinnedHostname)
        {
            // MySqlConnector ignores RemoteCertificateValidationCallback under VerifyFull/VerifyCA;
            // keep TLS mandatory (Required) and enforce strict chain + originalHost SAN/CN verification in our callback.
            csb.SslMode = MySqlSslMode.Required;
        }

        var builder = new MySqlDataSourceBuilder(csb.ConnectionString);
        if (enforcePinnedHostname)
        {
            var verifyHostname = originalSslMode == MySqlSslMode.VerifyFull;
            builder.UseRemoteCertificateValidationCallback((_, certificate, _, sslPolicyErrors) =>
                ValidatePinnedTlsCertificate(certificate, sslPolicyErrors, endpoint.OriginalHost, verifyHostname));
        }

        return builder.Build();
    }

    internal static bool ValidatePinnedTlsCertificate(
        X509Certificate? certificate,
        SslPolicyErrors sslPolicyErrors,
        string originalHost,
        bool verifyHostname)
    {
        if (certificate is null)
        {
            return false;
        }

        var nonHostnameErrors = sslPolicyErrors & ~SslPolicyErrors.RemoteCertificateNameMismatch;
        if (nonHostnameErrors != SslPolicyErrors.None)
        {
            return false;
        }

        if (!verifyHostname)
        {
            return true;
        }

        if (certificate is X509Certificate2 cert2)
        {
            return cert2.MatchesHostname(originalHost, allowWildcards: true, allowCommonName: true);
        }

        using var copy = new X509Certificate2(certificate);
        return copy.MatchesHostname(originalHost, allowWildcards: true, allowCommonName: true);
    }

    private static async Task<Dictionary<string, object?>> ReadCurrentRowAsync(MySqlDataReader reader, CancellationToken ct)
    {
        var row = new Dictionary<string, object?>(reader.FieldCount, StringComparer.Ordinal);
        for (var i = 0; i < reader.FieldCount; i++)
        {
            row[reader.GetName(i)] = await reader.IsDBNullAsync(i, ct) ? null : reader.GetValue(i);
        }

        return row;
    }
}
