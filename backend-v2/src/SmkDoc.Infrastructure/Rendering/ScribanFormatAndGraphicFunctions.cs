using System.Globalization;
using System.Text;
using QRCoder;
using ZXing;
using ZXing.Common;

namespace SmkDoc.Infrastructure.Rendering;

internal static class ScribanFormatAndGraphicFunctions
{
    public static string FormatNumber(object? value, int decimals, string? locale)
    {
        if (!TryConvertDecimal(value, out var dec))
        {
            return string.Empty;
        }

        var culture = ResolveCulture(locale);
        return dec.ToString($"N{Math.Clamp(decimals, 0, 6)}", culture);
    }

    public static string FormatCurrency(object? value, string currencyCode, string? locale)
    {
        if (!TryConvertDecimal(value, out var dec))
        {
            return string.Empty;
        }

        var culture = ResolveCulture(locale);
        var formatted = dec.ToString("N2", culture);
        return string.Equals(currencyCode, "THB", StringComparison.OrdinalIgnoreCase)
            ? $"฿{formatted}"
            : $"{currencyCode.ToUpperInvariant()} {formatted}";
    }

    public static string FormatDate(object? value, string pattern, string? locale, string? timeZone)
    {
        if (!TryConvertDateTimeOffset(value, out var dto))
        {
            return string.Empty;
        }

        var tz = ResolveTimeZone(timeZone);
        var local = TimeZoneInfo.ConvertTime(dto, tz);
        var culture = ResolveCulture(locale);
        return local.ToString(pattern, culture);
    }

    public static string BahtText(object? value) =>
        TryConvertDecimal(value, out var dec) ? ThaiBahtTextFormatter.Format(dec) : string.Empty;

    public static string NumberToWords(object? value, string? locale)
    {
        if (!TryConvertDecimal(value, out var dec))
        {
            return string.Empty;
        }

        return string.IsNullOrWhiteSpace(locale) || locale.StartsWith("th", StringComparison.OrdinalIgnoreCase)
            ? ThaiBahtTextFormatter.Format(dec)
            : dec.ToString("N2", ResolveCulture(locale));
    }

    public static string DefaultValue(object? value, object? fallback)
    {
        if (value is null)
        {
            return fallback?.ToString() ?? string.Empty;
        }

        var text = value.ToString();
        return string.IsNullOrEmpty(text) ? (fallback?.ToString() ?? string.Empty) : text;
    }

    public static string QrCode(string? text, int sizePx)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var ppm = Math.Clamp(sizePx / 25, 2, 20);
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        using var svgCode = new SvgQRCode(data);
        var svg = svgCode.GetGraphic(ppm);
        return $"data:image/svg+xml;base64,{Convert.ToBase64String(Encoding.UTF8.GetBytes(svg))}";
    }

    public static string Barcode(string? text, string symbology, int width, int height)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var writer = new BarcodeWriterSvg
        {
            Format = ParseBarcodeFormat(symbology),
            Options = new EncodingOptions
            {
                Width = Math.Clamp(width, 60, 1200),
                Height = Math.Clamp(height, 24, 400),
                Margin = 2,
                PureBarcode = true,
            },
        };

        var svg = writer.Write(text).Content;
        return $"data:image/svg+xml;base64,{Convert.ToBase64String(Encoding.UTF8.GetBytes(svg))}";
    }

    public static bool TryConvertDecimal(object? value, out decimal result)
    {
        switch (value)
        {
            case decimal d:
                result = d;
                return true;
            case int i:
                result = i;
                return true;
            case long l:
                result = l;
                return true;
            case double dbl:
                result = Convert.ToDecimal(dbl, CultureInfo.InvariantCulture);
                return true;
            case string s when decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed):
                result = parsed;
                return true;
            default:
                result = 0m;
                return false;
        }
    }

    private static bool TryConvertDateTimeOffset(object? value, out DateTimeOffset result)
    {
        switch (value)
        {
            case DateTimeOffset dto:
                result = dto;
                return true;
            case DateTime dt:
                result = new DateTimeOffset(DateTime.SpecifyKind(dt, DateTimeKind.Utc));
                return true;
            case string s when DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed):
                result = parsed;
                return true;
            default:
                result = default;
                return false;
        }
    }

    private static CultureInfo ResolveCulture(string? locale)
    {
        try
        {
            return string.IsNullOrWhiteSpace(locale) ? CultureInfo.GetCultureInfo("th-TH") : CultureInfo.GetCultureInfo(locale);
        }
        catch (CultureNotFoundException)
        {
            return CultureInfo.InvariantCulture;
        }
    }

    private static TimeZoneInfo ResolveTimeZone(string? timeZone)
    {
        if (string.IsNullOrWhiteSpace(timeZone))
        {
            return TimeZoneInfo.Utc;
        }

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timeZone);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    private static BarcodeFormat ParseBarcodeFormat(string symbology) =>
        symbology.Trim().ToUpperInvariant() switch
        {
            "CODE_39" or "CODE39" => BarcodeFormat.CODE_39,
            "EAN_13" or "EAN13" => BarcodeFormat.EAN_13,
            "EAN_8" or "EAN8" => BarcodeFormat.EAN_8,
            "UPC_A" or "UPCA" => BarcodeFormat.UPC_A,
            "ITF" => BarcodeFormat.ITF,
            _ => BarcodeFormat.CODE_128,
        };
}
