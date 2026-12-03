using System.Net;

namespace SmkDoc.Infrastructure.Security;

public sealed class SystemDnsAddressResolver : IDnsAddressResolver
{
    public Task<IPAddress[]> ResolveAsync(string host, CancellationToken ct) =>
        Dns.GetHostAddressesAsync(host, ct);
}
