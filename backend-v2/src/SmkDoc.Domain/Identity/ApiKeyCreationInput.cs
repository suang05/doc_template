using SmkDoc.Domain.Common;

namespace SmkDoc.Domain.Identity;

public sealed record ApiKeyCreationInput
{
    public required TenantId TenantId { get; init; }

    public required string Name { get; init; }

    public required string KeyPrefix { get; init; }

    public required string SecretHmacHash { get; init; }

    public required ApiKeyScope Scope { get; init; }

    public DateTimeOffset? ExpiresAt { get; init; }
}
