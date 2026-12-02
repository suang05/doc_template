namespace SmkDoc.Application.Features.Identity.Abstractions;

public sealed record RefreshTokenRecord
{
    public required Guid Id { get; init; }

    public required Guid UserId { get; init; }

    public required Guid FamilyId { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }

    public DateTimeOffset? RevokedAt { get; init; }
}
