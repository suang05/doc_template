using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Infrastructure.Configuration;

namespace SmkDoc.Infrastructure.Security;

public sealed class ConnectionHostValidator(
    ITenantEgressCidrReader cidrReader,
    IDnsAddressResolver dnsResolver,
    IOptions<EgressPolicyOptions> egressOptions,
    ILogger<ConnectionHostValidator> logger) : IConnectionHostValidator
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
            SecurityLogEvents.EgressDenied(logger, tenantId, host ?? string.Empty, port, "invalid_host_or_port");
            throw new SecurityViolationException("Target host or port is invalid.");
        }

        var trimmedHost = host.Trim();
        var addresses = await ResolveAddressesAsync(tenantId, trimmedHost, port, ct);
        if (addresses.Length == 0)
        {
            SecurityLogEvents.EgressDenied(logger, tenantId, trimmedHost, port, "empty_dns_result");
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
                SecurityLogEvents.EgressDenied(logger, tenantId, trimmedHost, port, "ip_range_blocked");
                throw new SecurityViolationException("Resolved target endpoint is denied by egress security policy.");
            }

            pinned ??= ip;
        }

        return new ValidatedEndpoint(trimmedHost, pinned!, port);
    }

    public async Task<IPAddress> ResolveAndPinWebhookHostAsync(
        string host,
        int port,
        IReadOnlyList<string> allowedEgressCidrs,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(host) || port is <= 0 or > 65535)
        {
            SecurityLogEvents.EgressDenied(logger, Guid.Empty, host ?? string.Empty, port, "webhook_invalid_host_or_port");
            throw new SecurityViolationException("Webhook target host or port is invalid.");
        }

        var trimmedHost = host.Trim();
        var addresses = await ResolveAddressesAsync(Guid.Empty, trimmedHost, port, ct);
        if (addresses.Length == 0)
        {
            SecurityLogEvents.EgressDenied(logger, Guid.Empty, trimmedHost, port, "webhook_empty_dns_result");
            throw new SecurityViolationException("Webhook host did not resolve to any IP address.");
        }

        var allowPrivateInDev = egressOptions.Value.AllowPrivateNetworkInDev;
        var parsedCidrs = ParseCidrs(allowedEgressCidrs);

        IPAddress? pinned = null;
        foreach (var rawIp in addresses)
        {
            var ip = NormalizeIp(rawIp);
            if (!IsPermittedIp(ip, parsedCidrs, allowPrivateInDev))
            {
                SecurityLogEvents.EgressDenied(logger, Guid.Empty, trimmedHost, port, "webhook_ip_range_blocked");
                throw new SecurityViolationException("Resolved webhook endpoint is denied by egress security policy.");
            }

            pinned ??= ip;
        }

        return pinned!;
    }

    private static List<IPNetwork> ParseCidrs(IReadOnlyList<string> rawCidrs)
    {
        var list = new List<IPNetwork>(rawCidrs.Count);
        foreach (var raw in rawCidrs)
        {
            if (IPNetwork.TryParse(raw, out var network))
            {
                list.Add(network);
            }
        }

        return list;
    }

    internal static bool IsPermittedIp(
        IPAddress ip,
        IReadOnlyList<IPNetwork> tenantAllowedCidrs,
        bool allowPrivateInDev)
    {
        var normalized = NormalizeIp(ip);
        if (IsAlwaysForbidden(normalized))
        {
            return false;
        }

        if (IsLoopback(normalized))
        {
            return allowPrivateInDev;
        }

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

    private async Task<IPAddress[]> ResolveAddressesAsync(Guid tenantId, string host, int port, CancellationToken ct)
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
            SecurityLogEvents.EgressDenied(logger, tenantId, host, port, "dns_resolution_failed");
            throw new SecurityViolationException("Unable to resolve external target host.");
        }
    }
}
