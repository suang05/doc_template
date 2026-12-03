using System.Diagnostics;
using System.Globalization;
using Microsoft.Data.SqlClient;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Integration;
using SmkDoc.Infrastructure.Security;

namespace SmkDoc.Infrastructure.ExternalData;

public sealed class SqlServerDriverStrategy(ISqlQueryGuard sqlQueryGuard) : ISqlDriverStrategy
{
    private const string RoleCheckSql =
        """
        SELECT
            CAST(COALESCE(IS_MEMBER('db_datareader'), 0) AS int) AS IsDataReader,
            CASE WHEN
                COALESCE(IS_MEMBER('db_datawriter'), 0) = 1
                OR COALESCE(IS_MEMBER('db_owner'), 0) = 1
                OR COALESCE(IS_MEMBER('db_ddladmin'), 0) = 1
                OR COALESCE(IS_MEMBER('db_securityadmin'), 0) = 1
                OR COALESCE(IS_MEMBER('db_accessadmin'), 0) = 1
                OR COALESCE(IS_MEMBER('db_backupoperator'), 0) = 1
                OR COALESCE(IS_SRVROLEMEMBER('sysadmin'), 0) = 1
                OR COALESCE(IS_SRVROLEMEMBER('securityadmin'), 0) = 1
                OR COALESCE(IS_SRVROLEMEMBER('serveradmin'), 0) = 1
                OR COALESCE(IS_SRVROLEMEMBER('setupadmin'), 0) = 1
                OR COALESCE(IS_SRVROLEMEMBER('processadmin'), 0) = 1
                OR COALESCE(IS_SRVROLEMEMBER('diskadmin'), 0) = 1
                OR COALESCE(IS_SRVROLEMEMBER('dbcreator'), 0) = 1
                OR COALESCE(IS_SRVROLEMEMBER('bulkadmin'), 0) = 1
                OR COALESCE(HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'INSERT'), 0) = 1
                OR COALESCE(HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'UPDATE'), 0) = 1
                OR COALESCE(HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'DELETE'), 0) = 1
                OR COALESCE(HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'ALTER'), 0) = 1
                OR COALESCE(HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'CONTROL'), 0) = 1
                OR COALESCE(HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'EXECUTE'), 0) = 1
                OR COALESCE(HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'TAKE OWNERSHIP'), 0) = 1
            THEN 1 ELSE 0 END AS HasElevatedPrivileges,
            @@VERSION AS ServerVersion;
        """;

    public DatabaseProvider Provider => DatabaseProvider.SqlServer;

    public (string Host, int Port) ExtractHostAndPort(string plainConnectionString)
    {
        SqlConnectionStringBuilder csb;
        try
        {
            csb = new SqlConnectionStringBuilder(plainConnectionString);
        }
        catch (ArgumentException)
        {
            throw DomainValidationException.InvalidFormat("connectionString", "Malformed SQL Server connection string.");
        }

        var rawSource = (csb.DataSource ?? string.Empty).Trim();
        if (rawSource.StartsWith("tcp:", StringComparison.OrdinalIgnoreCase))
        {
            rawSource = rawSource[4..];
        }

        var parts = rawSource.Split(',', 2, StringSplitOptions.TrimEntries);
        var host = parts[0].Split('\\', 2)[0].Trim();
        var port = parts.Length == 2 && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : 1433;

        if (string.IsNullOrWhiteSpace(host) || port is <= 0 or > 65535)
        {
            throw DomainValidationException.InvalidFormat("connectionString", "SQL Server connection string requires a valid Data Source.");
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
            await using var conn = new SqlConnection(BuildPinnedConnectionString(plainConnectionString, endpoint));
            await conn.OpenAsync(ct);

            await using var cmd = new SqlCommand(RoleCheckSql, conn) { CommandTimeout = 5 };
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            await reader.ReadAsync(ct);

            var isDataReader = reader.GetInt32(0) == 1;
            var hasElevatedPrivileges = reader.GetInt32(1) == 1;
            var version = await reader.IsDBNullAsync(2, ct) ? null : reader.GetString(2);

            var readOnlyVerified = isDataReader && !hasElevatedPrivileges;
            return new ConnectivityCheckDto
            {
                Reachable = true,
                LatencyMs = sw.ElapsedMilliseconds,
                ServerVersion = version,
                ReadOnlyVerified = readOnlyVerified,
                ErrorCode = readOnlyVerified ? null : ErrorCodes.Forbidden,
                Message = readOnlyVerified
                    ? null
                    : "SQL Server login must be restricted to db_datareader only (missing db_datareader or elevated write/admin permissions detected).",
            };
        }
        catch (SqlException ex)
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

        await using var conn = new SqlConnection(BuildPinnedConnectionString(input.PlainConnectionString, input.Endpoint));
        await conn.OpenAsync(ct);

        await using var cmd = new SqlCommand(input.Sql, conn) { CommandTimeout = 15 };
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

    internal static string BuildPinnedConnectionString(string plainConnectionString, ValidatedEndpoint endpoint)
    {
        var csb = new SqlConnectionStringBuilder(plainConnectionString)
        {
            DataSource = string.Create(CultureInfo.InvariantCulture, $"tcp:{endpoint.PinnedIp},{endpoint.Port}"),
            HostNameInCertificate = endpoint.OriginalHost,
            ApplicationIntent = ApplicationIntent.ReadOnly,
            IntegratedSecurity = false,
            Pooling = false,
            ConnectTimeout = 5,
        };
        return csb.ConnectionString;
    }
}
