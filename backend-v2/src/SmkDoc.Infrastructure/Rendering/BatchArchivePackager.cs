using System.IO.Compression;
using System.Text.Json;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Infrastructure.Persistence;
using SmkDoc.Infrastructure.Storage;

namespace SmkDoc.Infrastructure.Rendering;

internal static class BatchArchivePackager
{
    private const int CopyBufferSize = 65_536;

    public static async Task<BatchArchiveResult> PackageAsync(
        BatchArchiveInput input,
        IStoragePort storagePort,
        CancellationToken ct)
    {
        var manifest = new BatchManifestDocument
        {
            JobId = input.JobId,
            TenantId = input.TenantId,
            Status = input.FinalStatus,
            TotalCount = input.TotalCount,
            SucceededCount = input.SucceededEntries.Count,
            FailedCount = input.FailedItems.Count,
            CompletedAt = input.CompletedAt,
            SucceededItems = [.. input.SucceededEntries.Select(e => new BatchManifestSucceededItem
            {
                ItemIndex = e.ItemIndex,
                DocumentRef = e.DocumentRef,
                DocumentId = e.DocumentId,
                ArchiveEntryPath = e.ArchiveEntryPath,
                FileSizeBytes = e.FileSizeBytes,
                Sha256Hex = e.Sha256Hex,
            })],
            FailedItems = input.FailedItems,
        };

        var manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifest, PlatformJsonOptions.Default);
        var manifestKey = StorageObjectKeys.JobManifest(input.TenantId, input.JobId);
        await using (var manifestSpool = new HybridSpoolStream())
        {
            await manifestSpool.WriteAsync(manifestBytes, ct);
            await manifestSpool.ComputeSha256Async(ct);
            await storagePort.UploadAsync(manifestKey, manifestSpool, "application/json", ct);
        }

        if (!input.BundleAsZip)
        {
            return new BatchArchiveResult(null, manifestKey);
        }

        var archiveKey = StorageObjectKeys.JobArchive(input.TenantId, input.JobId);
        await using var zipSpool = new HybridSpoolStream();
        using (var archive = new ZipArchive(zipSpool, ZipArchiveMode.Create, leaveOpen: true))
        {
            var manifestEntry = archive.CreateEntry("manifest.json", CompressionLevel.Optimal);
            await using (var manifestStream = await manifestEntry.OpenAsync(ct))
            {
                await manifestStream.WriteAsync(manifestBytes, ct);
            }

            foreach (var spec in input.SucceededEntries)
            {
                var entry = archive.CreateEntry(spec.ArchiveEntryPath, CompressionLevel.Optimal);
                await using var entryStream = await entry.OpenAsync(ct);
                await using var docStream = await storagePort.DownloadAsync(spec.StorageKey, ct);
                await docStream.CopyToAsync(entryStream, CopyBufferSize, ct);
            }
        }

        await zipSpool.ComputeSha256Async(ct);
        await storagePort.UploadAsync(archiveKey, zipSpool, "application/zip", ct);
        return new BatchArchiveResult(archiveKey, manifestKey);
    }
}
