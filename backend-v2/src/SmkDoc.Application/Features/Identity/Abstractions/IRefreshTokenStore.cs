namespace SmkDoc.Application.Features.Identity.Abstractions;

public interface IRefreshTokenStore
{
    Task<Guid> CreateAsync(
        Guid userId,
        Guid familyId,
        string tokenHashHex,
        DateTimeOffset expiresAt,
        CancellationToken ct);

    Task<RefreshTokenRecord?> FindByTokenHashAsync(string tokenHashHex, CancellationToken ct);

    Task<bool> MarkReplacedAsync(Guid tokenId, Guid replacedById, DateTimeOffset revokedAt, CancellationToken ct);

    Task RevokeFamilyAsync(Guid familyId, DateTimeOffset revokedAt, CancellationToken ct);

    Task RevokeAllForUserAsync(Guid userId, DateTimeOffset revokedAt, CancellationToken ct);
}
