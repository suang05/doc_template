using Microsoft.Extensions.Logging;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Infrastructure.Storage;

public sealed class FontAssetIngestor(
    IStoragePort storagePort,
    TimeProvider timeProvider,
    ILogger<FontAssetIngestor> logger) : IFontAssetIngestor
{
    private const long MaxFontBytes = 10L * 1024 * 1024;

    public async Task<StoredFontAsset> ValidateAndUploadAsync(
        Guid tenantId,
        string slug,
        string fileName,
        Stream source,
        CancellationToken ct)
    {
        var ext = Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();
        var contentType = ext switch
        {
            "ttf" => "font/ttf",
            "otf" => "font/otf",
            "woff2" => "font/woff2",
            _ => throw new DomainValidationException(
                $"Unsupported font extension '.{ext}'. Allowed: .ttf, .otf, .woff2.",
                ErrorCodes.UnsupportedFormat),
        };

        await using var spool = new HybridSpoolStream();
        await spool.CopyFromAsync(source, MaxFontBytes, ct);
        ValidateMagicBytes(spool, ext);

        var fontId = Guid.CreateVersion7();
        var storageKey = StorageObjectKeys.FontAsset(tenantId, fontId, slug, ext);
        spool.Rewind();
        await storagePort.UploadAsync(storageKey, spool, contentType, ct);

        return new StoredFontAsset
        {
            FontId = fontId,
            FileExtension = ext,
            StorageKey = storageKey,
            Sha256Hex = spool.Sha256Hex,
            UploadedAt = timeProvider.GetUtcNow(),
        };
    }

    public async Task DeleteBestEffortAsync(string storageKey, CancellationToken ct)
    {
        try
        {
            await storagePort.DeleteAsync(storageKey, ct);
        }
        catch (OperationCanceledException ex)
        {
            StorageLogEvents.OrphanCleanupFailed(logger, storageKey, ex);
        }
        catch (IOException ex)
        {
            StorageLogEvents.OrphanCleanupFailed(logger, storageKey, ex);
        }
        catch (ExternalServiceException ex)
        {
            StorageLogEvents.OrphanCleanupFailed(logger, storageKey, ex);
        }
    }

    private static void ValidateMagicBytes(Stream spool, string ext)
    {
        spool.Position = 0;
        Span<byte> header = stackalloc byte[4];
        if (spool.Read(header) != 4)
        {
            throw new DomainValidationException("Font file is too small or empty.", ErrorCodes.UnsupportedFormat);
        }

        var valid = ext switch
        {
            "ttf" => (header[0] == 0x00 && header[1] == 0x01 && header[2] == 0x00 && header[3] == 0x00)
                || (header[0] == 0x74 && header[1] == 0x72 && header[2] == 0x75 && header[3] == 0x65),
            "otf" => header[0] == 0x4F && header[1] == 0x54 && header[2] == 0x54 && header[3] == 0x4F,
            "woff2" => header[0] == 0x77 && header[1] == 0x4F && header[2] == 0x46 && header[3] == 0x32,
            _ => false,
        };

        if (!valid)
        {
            throw new DomainValidationException(
                $"Uploaded font file header does not match expected '.{ext}' magic bytes.",
                ErrorCodes.UnsupportedFormat);
        }

        spool.Position = 0;
    }
}
