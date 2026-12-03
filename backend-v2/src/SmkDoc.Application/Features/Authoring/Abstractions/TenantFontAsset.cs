namespace SmkDoc.Application.Features.Authoring.Abstractions;

public sealed record TenantFontAsset
{
    public required Guid FontId { get; init; }

    public required string Slug { get; init; }

    public required string FileExt { get; init; }

    public required string FamilyName { get; init; }

    public required int Weight { get; init; }

    public required string Style { get; init; }

    public required string StorageKey { get; init; }

    public required string Sha256Hex { get; init; }
}
