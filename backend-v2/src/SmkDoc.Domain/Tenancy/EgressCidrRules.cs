using System.Net;
using System.Net.Sockets;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Domain.Tenancy;

public static class EgressCidrRules
{
    public const int MaxAllowedEntries = 50;

    private static readonly IPNetwork Ipv4Loopback = new(new IPAddress([127, 0, 0, 0]), 8);
    private static readonly IPNetwork Ipv4LinkLocal = new(new IPAddress([169, 254, 0, 0]), 16);
    private static readonly IPAddress Ipv4MetadataEndpoint = new([169, 254, 169, 254]);
    private static readonly IPNetwork Ipv6Loopback = new(IPAddress.IPv6Loopback, 128);
    private static readonly IPNetwork Ipv6LinkLocal = new(
        new IPAddress([0xFE, 0x80, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]),
        10);

    public static bool IsValidCidr(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Length > 64)
        {
            return false;
        }

        var trimmed = raw.Trim();
        if (!trimmed.Contains('/', StringComparison.Ordinal)
            || !IPNetwork.TryParse(trimmed, out var network)
            || network.PrefixLength <= 0)
        {
            return false;
        }

        return !IsForbiddenNetwork(network);
    }

    public static IReadOnlyList<string> ValidateAndNormalize(IReadOnlyList<string> rawCidrs)
    {
        if (rawCidrs.Count > MaxAllowedEntries)
        {
            throw DomainValidationException.InvalidFormat(
                nameof(Tenant.AllowedEgressCidrs),
                $"At most {MaxAllowedEntries} CIDR entries are permitted.");
        }

        var normalized = new List<string>(rawCidrs.Count);
        foreach (var raw in rawCidrs)
        {
            if (!IsValidCidr(raw))
            {
                throw DomainValidationException.InvalidFormat(nameof(Tenant.AllowedEgressCidrs), raw ?? string.Empty);
            }

            var canonical = IPNetwork.Parse(raw.Trim()).ToString();
            if (!normalized.Contains(canonical, StringComparer.Ordinal))
            {
                normalized.Add(canonical);
            }
        }

        return normalized;
    }

    private static bool IsForbiddenNetwork(IPNetwork network)
    {
        var baseAddress = network.BaseAddress;
        if (baseAddress.AddressFamily == AddressFamily.InterNetwork)
        {
            return Ipv4Loopback.Contains(baseAddress)
                || Ipv4LinkLocal.Contains(baseAddress)
                || network.Contains(IPAddress.Loopback)
                || network.Contains(Ipv4MetadataEndpoint);
        }

        if (baseAddress.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return Ipv6Loopback.Contains(baseAddress)
                || Ipv6LinkLocal.Contains(baseAddress)
                || network.Contains(IPAddress.IPv6Loopback);
        }

        return true;
    }
}
