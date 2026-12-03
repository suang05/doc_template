using System.Net;

namespace SmkDoc.Infrastructure.Security;

public interface IConnectionHostValidator
{
    Task<ValidatedEndpoint> ResolveAndPinAsync(Guid tenantId, string host, int port, CancellationToken ct);

    Task<IPAddress> ResolveAndPinWebhookHostAsync(
        string host,
        int port,
        IReadOnlyList<string> allowedEgressCidrs,
        CancellationToken ct);
}
