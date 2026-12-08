using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Minio;
using Minio.DataModel.Args;
using Minio.Exceptions;
using Polly;
using Polly.CircuitBreaker;
using Polly.RateLimiting;
using Polly.Timeout;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Infrastructure.Configuration;

namespace SmkDoc.Infrastructure.Storage;

public sealed class MinioStorageAdapter(
    IMinioClient minioClient,
    IOptions<MinioOptions> options,
    [FromKeyedServices(MinioResiliencePipeline.ServiceKey)] ResiliencePipeline resiliencePipeline,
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

            await ExecuteWithResilienceAsync(
                async token =>
                {
                    if (content.CanSeek)
                    {
                        content.Position = 0;
                    }

                    var objectSize = content.CanSeek ? content.Length : -1;
                    var args = new PutObjectArgs()
                        .WithBucket(options.Value.BucketName)
                        .WithObject(objectKey)
                        .WithStreamData(content)
                        .WithObjectSize(objectSize);

                    if (content is HybridSpoolStream spool && !string.IsNullOrWhiteSpace(spool.Sha256Hex))
                    {
                        args = args.WithHeaders(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                        {
                            ["X-Amz-Meta-Sha256"] = spool.Sha256Hex,
                        });
                    }

                    args = args.WithContentType(contentType);
                    await minioClient.PutObjectAsync(args, token);
                },
                ct);
        }
        catch (Exception ex) when (IsMappedStorageFault(ex))
        {
            throw TranslateStorageFault("Upload", objectKey, ex);
        }
    }

    public async Task<Stream> DownloadAsync(string objectKey, CancellationToken ct)
    {
        var spool = new HybridSpoolStream();
        try
        {
            await ExecuteWithResilienceAsync(
                async token =>
                {
                    spool.SetLength(0);
                    spool.Position = 0;
                    var args = new GetObjectArgs()
                        .WithBucket(options.Value.BucketName)
                        .WithObject(objectKey)
                        .WithCallbackStream((stream, copyToken) => stream.CopyToAsync(spool, CopyBufferSize, copyToken));

                    await minioClient.GetObjectAsync(args, token);
                },
                ct);

            spool.Rewind();
            return spool;
        }
        catch (Exception ex) when (IsMappedStorageFault(ex))
        {
            await spool.DisposeAsync();
            throw TranslateStorageFault("Download", objectKey, ex);
        }
        catch
        {
            await spool.DisposeAsync();
            throw;
        }
    }

    public async Task DeleteAsync(string objectKey, CancellationToken ct)
    {
        try
        {
            await ExecuteWithResilienceAsync(
                async token =>
                {
                    var args = new RemoveObjectArgs()
                        .WithBucket(options.Value.BucketName)
                        .WithObject(objectKey);

                    await minioClient.RemoveObjectAsync(args, token);
                },
                ct);
        }
        catch (ObjectNotFoundException)
        {
            // Idempotent delete.
        }
        catch (Exception ex) when (IsMappedStorageFault(ex))
        {
            throw TranslateStorageFault("Delete", objectKey, ex);
        }
    }

    public async Task<bool> ExistsAsync(string objectKey, CancellationToken ct)
    {
        try
        {
            await ExecuteWithResilienceAsync(
                async token =>
                {
                    var args = new StatObjectArgs()
                        .WithBucket(options.Value.BucketName)
                        .WithObject(objectKey);

                    await minioClient.StatObjectAsync(args, token);
                },
                ct);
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
        catch (Exception ex) when (IsMappedStorageFault(ex))
        {
            throw TranslateStorageFault("Exists", objectKey, ex);
        }
    }

    public void Dispose() => _bucketLock.Dispose();

    private async Task ExecuteWithResilienceAsync(Func<CancellationToken, ValueTask> action, CancellationToken ct)
    {
        var originalCulture = CultureInfo.CurrentCulture;
        var originalUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
            await resiliencePipeline.ExecuteAsync(action, ct);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.CurrentUICulture = originalUiCulture;
        }
    }

    private static bool IsMappedStorageFault(Exception ex) =>
        ex is TimeoutRejectedException
            or BrokenCircuitException
            or RateLimiterRejectedException
            or MinioException
            or HttpRequestException
            or IOException;

    private Exception TranslateStorageFault(string operation, string objectKey, Exception ex)
    {
        StorageLogEvents.StorageOperationFailed(logger, operation, objectKey, ex);
        if (ex is TimeoutRejectedException)
        {
            return new TimeoutException($"Object storage {operation.ToLowerInvariant()} timed out for '{objectKey}'.", ex);
        }

        return new ExternalServiceException($"Object storage {operation.ToLowerInvariant()} failed for '{objectKey}'.", ex);
    }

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
            await ExecuteWithResilienceAsync(
                async token =>
                {
                    var exists = await minioClient.BucketExistsAsync(
                        new BucketExistsArgs().WithBucket(bucketName),
                        token);
                    if (!exists)
                    {
                        await minioClient.MakeBucketAsync(
                            new MakeBucketArgs().WithBucket(bucketName),
                            token);
                    }
                },
                ct);

            _bucketEnsured = true;
        }
        finally
        {
            _bucketLock.Release();
        }
    }
}
