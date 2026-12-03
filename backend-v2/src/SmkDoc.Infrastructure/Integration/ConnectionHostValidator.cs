using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Options;
using Npgsql;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Infrastructure.Configuration;

namespace SmkDoc.Infrastructure.Integration;

public sealed record ValidatedEndpoint(string OriginalHost, IPAddress PinnedIp, int Port);

public interface IDnsAddressResolver
{
    Task<IPAddress[]> ResolveAsync(string host, CancellationToken ct);
}

public sealed class SystemDnsAddressResolver : IDnsAddressResolver
{
    public Task<IPAddress[]> ResolveAsync(string host, CancellationToken ct) =>
        Dns.GetHostAddressesAsync(host, ct);
}

public interface IConnectionHostValidator
{
    Task<ValidatedEndpoint> ResolveAndPinAsync(Guid tenantId, string host, int port, CancellationToken ct);
}

public interface ITenantEgressCidrReader
{
    Task<IReadOnlyList<IPNetwork>> GetAllowedCidrsAsync(Guid tenantId, CancellationToken ct);
}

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

public sealed class ConnectionHostValidator(
    ITenantEgressCidrReader cidrReader,
    IDnsAddressResolver dnsResolver,
    IOptions<EgressPolicyOptions> egressOptions) : IConnectionHostValidator
{
    private static readonly IPNetwork Ipv4Loopback = new(new IPAddress([127, 0, 0, 0]), 8);
    private static readonly IPNetwork Ipv4LinkLocal = new(new IPAddress([169, 254, 0, 0]), 16);
    private static readonly IPNetwork Ipv4Cgnat = new(new IPAddress([100, 64, 0, 0]), 10);
    private static readonly IPNetwork Ipv4Multicast = new(new IPAddress([224, 0, 0, 0]), 4);
    private static readonly IPNetwork Ipv4Rfc1918A = new(new IPAddress([10, 0, 0, 0]), 8);
    private static readonly IPNetwork Ipv4Rfc1918B = new(new IPAddress([172, 16, 0, 0]), 12);
    private static readonly IPNetwork Ipv4Rfc1918C = new(new IPAddress([192, 168, 0, 0]), 16);
    private static readonly IPNetwork Ipv6LinkLocal = new(new IPAddress([0xFE, 0x80, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]), 10);
    private static readonly IPNetwork Ipv6Ula = new(new IPAddress([0xFC, 0x00, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]), 7);
    private static readonly IPNetwork Ipv6Multicast = new(new IPAddress([0xFF, 0x00, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]), 8);

    public async Task<ValidatedEndpoint> ResolveAndPinAsync(
        Guid tenantId,
        string host,
        int port,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(host) || port is <= 0 or > 65535)
        {
            throw new SecurityViolationException("Target host or port is invalid.");
        }

        var trimmedHost = host.Trim();
        var addresses = await ResolveAddressesAsync(trimmedHost, ct);
        if (addresses.Length == 0)
        {
            throw new SecurityViolationException("Target host did not resolve to any IP address.");
        }

        var allowPrivateInDev = egressOptions.Value.AllowPrivateNetworkInDev;
        IReadOnlyList<IPNetwork>? allowedCidrs = null;

        IPAddress? pinned = null;
        foreach (var rawIp in addresses)
        {
            var ip = NormalizeIp(rawIp);
            if (!allowPrivateInDev && IsPrivateRange(ip))
            {
                allowedCidrs ??= await cidrReader.GetAllowedCidrsAsync(tenantId, ct);
            }

            if (!IsPermittedIp(ip, allowedCidrs ?? [], allowPrivateInDev))
            {
                throw new SecurityViolationException("Resolved target endpoint is denied by egress security policy.");
            }

            pinned ??= ip;
        }

        return new ValidatedEndpoint(trimmedHost, pinned!, port);
    }

    internal static bool IsPermittedIp(
        IPAddress ip,
        IReadOnlyList<IPNetwork> tenantAllowedCidrs,
        bool allowPrivateInDev)
    {
        var normalized = NormalizeIp(ip);

        // Link-local / Cloud IMDS (169.254.0.0/16, fe80::/10) and Unspecified/Multicast are NEVER allowed.
        if (IsAlwaysForbidden(normalized))
        {
            return false;
        }

        // Loopback is forbidden in production; allowed strictly when AllowPrivateNetworkInDev is enabled.
        if (IsLoopback(normalized))
        {
            return allowPrivateInDev;
        }

        // RFC 1918 / IPv6 ULA / CGNAT are forbidden unless explicitly matched by Tenant.AllowedEgressCidrs or dev flag.
        if (IsPrivateRange(normalized))
        {
            return allowPrivateInDev || tenantAllowedCidrs.Any(cidr => cidr.Contains(normalized));
        }

        return true;
    }

    private static IPAddress NormalizeIp(IPAddress ip) =>
        ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip;

    private static bool IsAlwaysForbidden(IPAddress ip)
    {
        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            return ip.Equals(IPAddress.Any)
                || ip.Equals(IPAddress.Broadcast)
                || Ipv4LinkLocal.Contains(ip)
                || Ipv4Multicast.Contains(ip);
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return ip.Equals(IPAddress.IPv6Any)
                || Ipv6LinkLocal.Contains(ip)
                || Ipv6Multicast.Contains(ip);
        }

        return true;
    }

    private static bool IsLoopback(IPAddress ip) =>
        (ip.AddressFamily == AddressFamily.InterNetwork && Ipv4Loopback.Contains(ip))
        || (ip.AddressFamily == AddressFamily.InterNetworkV6 && IPAddress.IsLoopback(ip));

    private static bool IsPrivateRange(IPAddress ip)
    {
        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            return Ipv4Rfc1918A.Contains(ip)
                || Ipv4Rfc1918B.Contains(ip)
                || Ipv4Rfc1918C.Contains(ip)
                || Ipv4Cgnat.Contains(ip);
        }

        return ip.AddressFamily == AddressFamily.InterNetworkV6 && Ipv6Ula.Contains(ip);
    }

    private async Task<IPAddress[]> ResolveAddressesAsync(string host, CancellationToken ct)
    {
        if (IPAddress.TryParse(host, out var literal))
        {
            return [literal];
        }

        try
        {
            return await dnsResolver.ResolveAsync(host, ct);
        }
        catch (SocketException)
        {
            throw new SecurityViolationException("Unable to resolve external target host.");
        }
    }
}
