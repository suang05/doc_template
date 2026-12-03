using SmkDoc.Domain.Common;

namespace SmkDoc.Domain.Authoring;

public sealed record FontCreationInput
{
    public required TenantId TenantId { get; init; }

    public required FontSlug Slug { get; init; }

    public required string FileExt { get; init; }

    public required string FamilyName { get; init; }

    public required int Weight { get; init; }

    public required string Style { get; init; }

    public required string StorageKey { get; init; }

    public required Sha256Hash Sha256 { get; init; }
}
