namespace SmkDoc.Application.Features.Identity.Abstractions;

public interface IApiKeyAuthenticator
{
    Task<ResolvedApiKeyRecord?> ResolveByPrefixAsync(string keyPrefix, CancellationToken ct);

    Task InvalidatePrefixAsync(string keyPrefix, CancellationToken ct);
}
