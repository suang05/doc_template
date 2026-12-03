using System.Net;

namespace SmkDoc.Infrastructure.Security;

public interface IDnsAddressResolver
{
    Task<IPAddress[]> ResolveAsync(string host, CancellationToken ct);
}
