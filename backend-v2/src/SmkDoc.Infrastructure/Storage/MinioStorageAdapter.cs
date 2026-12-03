using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Minio;
using Minio.DataModel.Args;
using Minio.Exceptions;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Infrastructure.Configuration;

namespace SmkDoc.Infrastructure.Storage;

public sealed class MinioStorageAdapter(
    IMinioClient minioClient,
    IOptions<MinioOptions> options,
    ILogger<MinioStorageAdapter> logger) : IStoragePort, IDisposable
{
    private const int CopyBufferSize = 65_536;
    private readonly SemaphoreSlim _bucketLock = new(1, 1);
    private bool _bucketEnsured;

    public async Task UploadAsync(string objectKey, Stream content, string contentType, CancellationToken ct)
    {
        try
        {
            await EnsureBucketExistsAsync(ct);

            if (content.CanSeek)
            {
                content.Position = 0;
            }

            var objectSize = content.CanSeek ? content.Length : -1;
            var args = new PutObjectArgs()
                .WithBucket(options.Value.BucketName)
                .WithObject(objectKey)
                .WithStreamData(content)
                .WithObjectSize(objectSize)
                .WithContentType(contentType);

            if (content is HybridSpoolStream spool && !string.IsNullOrWhiteSpace(spool.Sha256Hex))
            {
                args.WithHeaders(new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["x-amz-meta-sha256"] = spool.Sha256Hex,
                });
            }

            await minioClient.PutObjectAsync(args, ct);
        }
        catch (MinioException ex)
        {
            StorageLogEvents.StorageOperationFailed(logger, "Upload", objectKey, ex);
            throw new ExternalServiceException($"Object storage upload failed for '{objectKey}'.", ex);
        }
        catch (HttpRequestException ex)
        {
            StorageLogEvents.StorageOperationFailed(logger, "Upload", objectKey, ex);
            throw new ExternalServiceException($"Object storage is unreachable during upload for '{objectKey}'.", ex);
        }
    }

    public async Task<Stream> DownloadAsync(string objectKey, CancellationToken ct)
    {
        var spool = new HybridSpoolStream();
        try
        {
            var args = new GetObjectArgs()
                .WithBucket(options.Value.BucketName)
                .WithObject(objectKey)
                .WithCallbackStream((stream, token) => stream.CopyToAsync(spool, CopyBufferSize, token));

            await minioClient.GetObjectAsync(args, ct);
            spool.Rewind();
            return spool;
        }
        catch (MinioException ex)
        {
            await spool.DisposeAsync();
            StorageLogEvents.StorageOperationFailed(logger, "Download", objectKey, ex);
            throw new ExternalServiceException($"Object storage download failed for '{objectKey}'.", ex);
        }
        catch (HttpRequestException ex)
        {
            await spool.DisposeAsync();
            StorageLogEvents.StorageOperationFailed(logger, "Download", objectKey, ex);
            throw new ExternalServiceException($"Object storage is unreachable during download for '{objectKey}'.", ex);
        }
    }

    public async Task DeleteAsync(string objectKey, CancellationToken ct)
    {
        try
        {
            var args = new RemoveObjectArgs()
                .WithBucket(options.Value.BucketName)
                .WithObject(objectKey);

            await minioClient.RemoveObjectAsync(args, ct);
        }
        catch (ObjectNotFoundException)
        {
            // Idempotent delete.
        }
        catch (MinioException ex)
        {
            StorageLogEvents.StorageOperationFailed(logger, "Delete", objectKey, ex);
            throw new ExternalServiceException($"Object storage delete failed for '{objectKey}'.", ex);
        }
        catch (HttpRequestException ex)
        {
            StorageLogEvents.StorageOperationFailed(logger, "Delete", objectKey, ex);
            throw new ExternalServiceException($"Object storage is unreachable during delete for '{objectKey}'.", ex);
        }
    }

    public async Task<bool> ExistsAsync(string objectKey, CancellationToken ct)
    {
        try
        {
            var args = new StatObjectArgs()
                .WithBucket(options.Value.BucketName)
                .WithObject(objectKey);

            await minioClient.StatObjectAsync(args, ct);
            return true;
        }
        catch (ObjectNotFoundException)
        {
            return false;
        }
        catch (BucketNotFoundException)
        {
            return false;
        }
        catch (MinioException ex)
        {
            StorageLogEvents.StorageOperationFailed(logger, "Exists", objectKey, ex);
            throw new ExternalServiceException($"Object storage existence check failed for '{objectKey}'.", ex);
        }
        catch (HttpRequestException ex)
        {
            StorageLogEvents.StorageOperationFailed(logger, "Exists", objectKey, ex);
            throw new ExternalServiceException($"Object storage is unreachable during existence check for '{objectKey}'.", ex);
        }
    }

    public void Dispose() => _bucketLock.Dispose();

    private async Task EnsureBucketExistsAsync(CancellationToken ct)
    {
        if (_bucketEnsured)
        {
            return;
        }

        await _bucketLock.WaitAsync(ct);
        try
        {
            if (_bucketEnsured)
            {
                return;
            }

            var bucketName = options.Value.BucketName;
            var exists = await minioClient.BucketExistsAsync(
                new BucketExistsArgs().WithBucket(bucketName),
                ct);
            if (!exists)
            {
                await minioClient.MakeBucketAsync(
                    new MakeBucketArgs().WithBucket(bucketName),
                    ct);
            }

            _bucketEnsured = true;
        }
        finally
        {
            _bucketLock.Release();
        }
    }
}
