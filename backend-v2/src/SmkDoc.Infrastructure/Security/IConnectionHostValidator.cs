namespace SmkDoc.Infrastructure.Security;

public interface IConnectionHostValidator
{
    Task<ValidatedEndpoint> ResolveAndPinAsync(Guid tenantId, string host, int port, CancellationToken ct);
}
