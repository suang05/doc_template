using System.Net;
using System.Text.Json;
using Dapper;
using Npgsql;

namespace SmkDoc.Infrastructure.Security;

public sealed class PostgresTenantEgressCidrReader(NpgsqlDataSource dataSource) : ITenantEgressCidrReader
{
    private const string TenantCidrsSql =
        "SELECT allowed_egress_cidrs::text FROM tenants WHERE id = @TenantId LIMIT 1;";

    public async Task<IReadOnlyList<IPNetwork>> GetAllowedCidrsAsync(Guid tenantId, CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        var json = await conn.ExecuteScalarAsync<string?>(
            new CommandDefinition(TenantCidrsSql, new { TenantId = tenantId }, cancellationToken: ct));

        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        var rawList = JsonSerializer.Deserialize<List<string>>(json) ?? [];
        var networks = new List<IPNetwork>(rawList.Count);
        foreach (var raw in rawList)
        {
            if (IPNetwork.TryParse(raw, out var net) && net.PrefixLength > 0)
            {
                networks.Add(net);
            }
        }

        return networks;
    }
}
