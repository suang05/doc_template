using SmkDoc.Application.Common.Interfaces;

namespace SmkDoc.Infrastructure.Storage;

public sealed class LocalFontCache(IStoragePort storagePort)
{
    private const int CopyBufferSize = 65_536;
    private static readonly string CacheDirectory = Path.Combine(Path.GetTempPath(), "smk-font-cache");

    public async Task<string> EnsureLocalFileAsync(
        string storageKey,
        string sha256Hex,
        string fileExtension,
        CancellationToken ct)
    {
        Directory.CreateDirectory(CacheDirectory);

        var safeExt = fileExtension.TrimStart('.').ToLowerInvariant();
        var targetPath = Path.Combine(CacheDirectory, $"{sha256Hex}.{safeExt}");
        if (File.Exists(targetPath))
        {
            return targetPath;
        }

        var tempPath = Path.Combine(CacheDirectory, $"{sha256Hex}-{Guid.CreateVersion7():N}.tmp");
        try
        {
            await using var remoteStream = await storagePort.DownloadAsync(storageKey, ct);
            await using (var fileStream = new FileStream(
                tempPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                CopyBufferSize,
                useAsync: true))
            {
                await remoteStream.CopyToAsync(fileStream, CopyBufferSize, ct);
            }

            File.Move(tempPath, targetPath, overwrite: true);
            return targetPath;
        }
        catch
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }

            throw;
        }
    }
}
