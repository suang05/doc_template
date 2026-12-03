namespace SmkDoc.Application.Features.Authoring.Abstractions;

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
