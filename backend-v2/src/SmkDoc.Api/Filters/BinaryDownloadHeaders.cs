using System.Net.Mime;
using SmkDoc.Application.Features.Rendering.Abstractions;

namespace SmkDoc.Api.Filters;

internal static class BinaryDownloadHeaders
{
    public static void Apply(HttpResponse response, BinaryStreamDto binary, bool inline)
    {
        response.Headers.CacheControl = "private, no-store";
        response.Headers.XContentTypeOptions = "nosniff";
        if (!string.IsNullOrWhiteSpace(binary.Sha256Hex))
        {
            response.Headers["X-Content-SHA256"] = binary.Sha256Hex;
        }

        var safeAscii = SanitizeAsciiFileName(binary.FileName);
        var encodedUtf8 = Uri.EscapeDataString(binary.FileName);
        var dispositionType = inline ? DispositionTypeNames.Inline : DispositionTypeNames.Attachment;
        response.Headers.ContentDisposition = $"{dispositionType}; filename=\"{safeAscii}\"; filename*=UTF-8''{encodedUtf8}";
    }

    private static string SanitizeAsciiFileName(string fileName)
    {
        var chars = fileName.Select(ch => ch is >= ' ' and <= '~' and not '"' and not '\\' and not ';' ? ch : '_').ToArray();
        return chars.Length == 0 ? "document.bin" : new string(chars);
    }
}
