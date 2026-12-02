namespace SmkDoc.Domain.Identity;

public interface IApiKeyRepository
{
    Task<ApiKey?> FindByIdAsync(ApiKeyId id, CancellationToken ct);

    void Add(ApiKey apiKey);
}
