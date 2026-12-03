using System.Buffers;
using System.IO.Compression;
using System.Xml;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Infrastructure.Authoring;

internal static class ZipSecurityScanner
{
    public const long MaxCompressedBytes = 20L * 1024 * 1024;
    public const long MaxUncompressedBytes = 50L * 1024 * 1024;
    public const int MaxEntryCount = 1_000;
    public const double MaxCompressionRatio = 100.0;

    private static readonly XmlReaderSettings SafeXmlSettings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        MaxCharactersFromEntities = 1024,
        MaxCharactersInDocument = 10_000_000,
    };

    public static void ValidateOpenXmlArchive(Stream spool)
    {
        spool.Position = 0;
        var compressedLength = spool.Length;
        if (compressedLength < 4 || compressedLength > MaxCompressedBytes)
        {
            throw new DomainValidationException(
                "OpenXML archive size is invalid or exceeds 20 MB.",
                ErrorCodes.ValidationFailed);
        }

        Span<byte> magic = stackalloc byte[4];
        if (spool.Read(magic) != 4 || magic[0] != 0x50 || magic[1] != 0x4B || magic[2] != 0x03 || magic[3] != 0x04)
        {
            throw new DomainValidationException(
                "Uploaded Office template does not have a valid ZIP/OpenXML magic header.",
                ErrorCodes.UnsupportedFormat);
        }

        spool.Position = 0;
        try
        {
            using var archive = new ZipArchive(spool, ZipArchiveMode.Read, leaveOpen: true);
            if (archive.Entries.Count == 0 || archive.Entries.Count > MaxEntryCount)
            {
                throw new DomainValidationException(
                    $"OpenXML archive entry count ({archive.Entries.Count}) exceeds security limits.",
                    ErrorCodes.ValidationFailed);
            }

            ScanEntries(archive, compressedLength);
        }
        catch (InvalidDataException)
        {
            throw new DomainValidationException(
                "Uploaded Office template is not a valid OpenXML archive.",
                ErrorCodes.UnsupportedFormat);
        }
        finally
        {
            spool.Position = 0;
        }
    }

    private static void ScanEntries(ZipArchive archive, long compressedLength)
    {
        long totalUncompressed = 0;
        var buffer = ArrayPool<byte>.Shared.Rent(65_536);

        try
        {
            foreach (var entry in archive.Entries)
            {
                if (entry.FullName.Contains("..", StringComparison.Ordinal))
                {
                    throw new DomainValidationException(
                        "OpenXML archive contains illegal path traversal entry.",
                        ErrorCodes.ValidationFailed);
                }

                totalUncompressed += MeasureEntryBytes(entry, buffer, totalUncompressed);
                var ratio = (double)totalUncompressed / Math.Max(1L, compressedLength);
                if (ratio > MaxCompressionRatio)
                {
                    throw new DomainValidationException(
                        "OpenXML archive compression ratio exceeds the 100:1 zip-bomb limit.",
                        ErrorCodes.ValidationFailed);
                }

                var isXml = entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
                    || entry.FullName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase);
                if (isXml)
                {
                    ValidateXmlAgainstXxe(entry);
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static long MeasureEntryBytes(ZipArchiveEntry entry, byte[] buffer, long runningTotal)
    {
        long entryBytes = 0;
        using var entryStream = entry.Open();
        int read;
        while ((read = entryStream.Read(buffer, 0, buffer.Length)) > 0)
        {
            entryBytes += read;
            if (runningTotal + entryBytes > MaxUncompressedBytes)
            {
                throw new DomainValidationException(
                    "OpenXML archive uncompressed payload exceeds the 50 MB zip-bomb limit.",
                    ErrorCodes.ValidationFailed);
            }
        }

        return entryBytes;
    }

    private static void ValidateXmlAgainstXxe(ZipArchiveEntry entry)
    {
        try
        {
            using var xmlStream = entry.Open();
            using var reader = XmlReader.Create(xmlStream, SafeXmlSettings);
            while (reader.Read())
            {
                // Intentionally consumes nodes to detect prohibited DTD/entity declarations.
            }
        }
        catch (XmlException)
        {
            throw new DomainValidationException(
                $"OpenXML part '{entry.FullName}' contains prohibited DTD/XXE or malformed XML.",
                ErrorCodes.ValidationFailed);
        }
    }
}
