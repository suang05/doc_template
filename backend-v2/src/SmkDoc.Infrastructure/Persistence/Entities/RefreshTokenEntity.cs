using SmkDoc.Domain.Identity;

namespace SmkDoc.Infrastructure.Persistence.Entities;

public sealed class RefreshTokenEntity
{
    public Guid Id { get; set; }

    public UserId UserId { get; set; }

    public Guid FamilyId { get; set; }

    public string TokenHash { get; set; } = string.Empty;

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    public Guid? ReplacedById { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
