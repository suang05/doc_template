namespace SmkDoc.Application.Common.Interfaces;

public interface IStoragePort
{
    Task UploadAsync(string objectKey, Stream content, string contentType, CancellationToken ct);

    Task<Stream> DownloadAsync(string objectKey, CancellationToken ct);

    Task DeleteAsync(string objectKey, CancellationToken ct);

    Task<bool> ExistsAsync(string objectKey, CancellationToken ct);
}
