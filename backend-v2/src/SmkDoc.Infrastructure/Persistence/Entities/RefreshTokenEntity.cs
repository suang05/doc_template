using SmkDoc.Domain.Identity;

namespace SmkDoc.Infrastructure.Persistence.Entities;

public sealed class RefreshTokenEntity
{
    private RefreshTokenEntity()
    {
    }

    public Guid Id { get; private init; }

    public UserId UserId { get; private init; }

    public Guid FamilyId { get; private init; }

    public string TokenHash { get; private init; } = string.Empty;

    public DateTimeOffset ExpiresAt { get; private init; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public Guid? ReplacedById { get; private set; }

    public DateTimeOffset CreatedAt { get; private init; }

    public static RefreshTokenEntity Create(
        UserId userId,
        Guid familyId,
        string tokenHash,
        DateTimeOffset expiresAt,
        DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            UserId = userId,
            FamilyId = familyId,
            TokenHash = tokenHash,
            ExpiresAt = expiresAt,
            CreatedAt = now,
        };

    public void MarkReplaced(Guid replacedById, DateTimeOffset revokedAt)
    {
        ReplacedById = replacedById;
        RevokedAt = revokedAt;
    }

    public void Revoke(DateTimeOffset revokedAt) => RevokedAt = revokedAt;
}
