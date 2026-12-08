using System.Globalization;
using System.Text;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Minio;
using Minio.DataModel.Args;
using SmkDoc.Application.Common.Models;
using SmkDoc.Infrastructure.Configuration;
using SmkDoc.Infrastructure.Storage;
using Xunit;

namespace SmkDoc.IntegrationTests.Storage;

public sealed class MinioObjectImmutabilityIntegrationTests : IAsyncLifetime
{
    private const string AccessKey = "smkminio";
    private const string SecretKey = "smkminiosecret123";
    private const string BucketName = "smk-it-artifacts";

    private readonly IContainer _minioContainer = new ContainerBuilder("minio/minio:latest")
        .WithEnvironment("MINIO_ROOT_USER", AccessKey)
        .WithEnvironment("MINIO_ROOT_PASSWORD", SecretKey)
        .WithCommand("server", "/data")
        .WithPortBinding(9000, assignRandomHostPort: true)
        .WithWaitStrategy(Wait.ForUnixContainer()
            .UntilHttpRequestIsSucceeded(r => r.ForPort(9000).ForPath("/minio/health/live")))
        .Build();

    public Task InitializeAsync() => _minioContainer.StartAsync();

    public Task DisposeAsync() => _minioContainer.DisposeAsync().AsTask();

    [Fact]
    public async Task MinioStorageAdapter_With_PollyV8_Preserves_Immutable_Document_Revisions_And_Sha256_Metadata()
    {
        var host = _minioContainer.Hostname;
        var port = _minioContainer.GetMappedPublicPort(9000);
        var endpoint = $"{host}:{port}";
        using var client = new MinioClient();
        var built = client.WithEndpoint(host, port).WithCredentials(AccessKey, SecretKey).WithSSL(false).Build();

        using var adapter = new MinioStorageAdapter(
            built,
            Options.Create(new MinioOptions
            {
                Endpoint = endpoint,
                AccessKey = AccessKey,
                SecretKey = SecretKey,
                BucketName = BucketName,
                UseSsl = false,
            }),
            MinioResiliencePipeline.Create(),
            NullLogger<MinioStorageAdapter>.Instance);

        var tenantId = Guid.CreateVersion7();
        var documentId = Guid.CreateVersion7();
        var v1Id = Guid.CreateVersion7();
        var v2Id = Guid.CreateVersion7();
        var now = new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

        var v1Key = StorageObjectKeys.RenderedDocument(tenantId, now, documentId, v1Id, "html");
        var v2Key = StorageObjectKeys.RenderedDocument(tenantId, now, documentId, v2Id, "html");
        Assert.NotEqual(v1Key, v2Key);

        string expectedV1Sha256;
        await using (var v1Spool = new HybridSpoolStream())
        {
            await using var v1Src = new MemoryStream(Encoding.UTF8.GetBytes("<h1>Document Version 1</h1>"));
            await v1Spool.CopyFromAsync(v1Src, 1024 * 1024, CancellationToken.None);
            expectedV1Sha256 = v1Spool.Sha256Hex;
            await adapter.UploadAsync(v1Key, v1Spool, "text/html; charset=utf-8", CancellationToken.None);
        }

        await using (var v2Spool = new HybridSpoolStream())
        {
            await using var v2Src = new MemoryStream(Encoding.UTF8.GetBytes("<h1>Document Version 2</h1>"));
            await v2Spool.CopyFromAsync(v2Src, 1024 * 1024, CancellationToken.None);
            await adapter.UploadAsync(v2Key, v2Spool, "text/html; charset=utf-8", CancellationToken.None);
        }

        Assert.True(await adapter.ExistsAsync(v1Key, CancellationToken.None));
        Assert.True(await adapter.ExistsAsync(v2Key, CancellationToken.None));

        // Verify x-amz-meta-sha256 header stored on MinIO object (direct SDK stat under InvariantCulture)
        var stat = await StatInInvariantCultureAsync(built, v1Key);
        var allHeaders = stat.MetaData.Concat(stat.ExtraHeaders).ToList();
        var shaEntry = allHeaders.FirstOrDefault(kv =>
            kv.Key.Equals("sha256", StringComparison.OrdinalIgnoreCase)
            || kv.Key.Equals("x-amz-meta-sha256", StringComparison.OrdinalIgnoreCase));
        Assert.False(
            string.IsNullOrWhiteSpace(shaEntry.Value),
            $"Expected sha256 metadata header, MetaData=[{string.Join(", ", stat.MetaData.Keys)}], ExtraHeaders=[{string.Join(", ", stat.ExtraHeaders.Keys)}]");
        Assert.Equal(expectedV1Sha256, shaEntry.Value);

        // Simulate Tx2 rollback orphan compensation deleting v2 -> immutable v1 MUST remain intact!
        await adapter.DeleteAsync(v2Key, CancellationToken.None);
        Assert.False(await adapter.ExistsAsync(v2Key, CancellationToken.None));
        Assert.True(await adapter.ExistsAsync(v1Key, CancellationToken.None));

        await using var downloaded = await adapter.DownloadAsync(v1Key, CancellationToken.None);
        using var reader = new StreamReader(downloaded, Encoding.UTF8);
        Assert.Equal("<h1>Document Version 1</h1>", await reader.ReadToEndAsync());
    }

    private static async Task<Minio.DataModel.ObjectStat> StatInInvariantCultureAsync(IMinioClient client, string objectKey)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            return await client.StatObjectAsync(
                new StatObjectArgs().WithBucket(BucketName).WithObject(objectKey),
                CancellationToken.None);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
