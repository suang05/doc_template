namespace SmkDoc.Application.Features.Authoring.Abstractions;

public sealed record StoredFontAsset
{
    public required Guid FontId { get; init; }

    public required string FileExtension { get; init; }

    public required string StorageKey { get; init; }

    public required string Sha256Hex { get; init; }

    public required DateTimeOffset UploadedAt { get; init; }
}

public interface IFontAssetIngestor
{
    Task<StoredFontAsset> ValidateAndUploadAsync(
        Guid tenantId,
        string slug,
        string fileName,
        Stream source,
        CancellationToken ct);

    Task DeleteBestEffortAsync(string storageKey, CancellationToken ct);
}
