namespace SmkDoc.Application.Features.Identity.Abstractions;

public sealed record ResolvedApiKeyRecord
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required string SecretHmacHash { get; init; }

    public required string Scope { get; init; }

    public DateTimeOffset? ExpiresAt { get; init; }

    public DateTimeOffset? RevokedAt { get; init; }
}
