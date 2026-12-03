using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Infrastructure.Rendering;

public static partial class ThaiTextNormalizer
{
    private const string ThaiBaseTypographyCss =
        """
        <style data-smk-typography="thai-enterprise">
          html, body {
            font-family: 'Sarabun', 'Noto Sans Thai', 'IBM Plex Sans Thai', 'Noto Sans', sans-serif;
            line-height: 1.45;
            word-break: normal;
            overflow-wrap: break-word;
            letter-spacing: normal !important;
            font-kerning: normal;
          }
          thead { display: table-header-group; }
          tr { break-inside: avoid; }
        </style>
        """;

    public static string NormalizeToNfc(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var nfc = text.Normalize(NormalizationForm.FormC);
        return ThaiDecomposedSaraAmRegex().Replace(nfc, "$1\u0E33");
    }

    [GeneratedRegex("\u0E4D([\u0E48-\u0E4B]?)\u0E32", RegexOptions.Compiled, matchTimeoutMilliseconds: 500)]
    private static partial Regex ThaiDecomposedSaraAmRegex();

    public static string EnsureThaiTypographyAndFonts(
        string html,
        RenderProfileDto profile,
        IReadOnlyList<TenantFontAsset> tenantFonts)
    {
        var normalized = NormalizeToNfc(html);
        var lang = string.IsNullOrWhiteSpace(profile.DefaultLocale) ? "th" : profile.DefaultLocale.Split('-')[0];
        var fontCss = BuildFontFaceCss(tenantFonts);
        var injectedHead = ThaiBaseTypographyCss + fontCss;

        if (!normalized.Contains("<html", StringComparison.OrdinalIgnoreCase))
        {
            return $"<!DOCTYPE html><html lang=\"{lang}\"><head><meta charset=\"utf-8\">{injectedHead}</head><body>{normalized}</body></html>";
        }

        if (normalized.Contains("</head>", StringComparison.OrdinalIgnoreCase))
        {
            var idx = normalized.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
            return normalized.Insert(idx, injectedHead);
        }

        var bodyIdx = normalized.IndexOf("<body", StringComparison.OrdinalIgnoreCase);
        return bodyIdx >= 0
            ? normalized.Insert(bodyIdx, $"<head><meta charset=\"utf-8\">{injectedHead}</head>")
            : injectedHead + normalized;
    }

    private static string BuildFontFaceCss(IReadOnlyList<TenantFontAsset> tenantFonts)
    {
        if (tenantFonts.Count == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        sb.AppendLine("<style data-smk-fonts=\"tenant\">");
        foreach (var font in tenantFonts)
        {
            var safeFile = $"{font.Sha256Hex}.{font.FileExt.TrimStart('.').ToLowerInvariant()}";
            var format = font.FileExt.TrimStart('.').ToLowerInvariant() switch
            {
                "woff2" => "woff2",
                "otf" => "opentype",
                _ => "truetype",
            };

            var safeFamily = font.FamilyName.Replace("'", string.Empty, StringComparison.Ordinal);
            sb.AppendLine(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"@font-face {{ font-family: '{safeFamily}'; src: url('{safeFile}') format('{format}'); font-weight: {font.Weight}; font-style: {font.Style}; }}"));
        }

        sb.AppendLine("</style>");
        return sb.ToString();
    }
}
