using System.Collections;
using Scriban.Runtime;

namespace SmkDoc.Infrastructure.Rendering;

public static class ScribanUniversalFunctions
{
    public static ScriptObject CreateRootScriptObject(
        IReadOnlyDictionary<string, object?> variables,
        IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>> datasets,
        string defaultLocale,
        string defaultTimeZone)
    {
        var root = new ScriptObject();
        RegisterFilterFunctions(root, defaultLocale, defaultTimeZone);

        foreach (var (key, value) in variables)
        {
            root[key] = ConvertToScribanValue(value);
        }

        var datasetsObj = new ScriptObject();
        foreach (var (alias, rows) in datasets)
        {
            var arr = new ScriptArray(rows.Count);
            foreach (var row in rows)
            {
                arr.Add(ConvertDictionary(row));
            }

            datasetsObj[alias] = arr;
        }

        root["datasets"] = datasetsObj;
        return root;
    }

    public static decimal Sum(IEnumerable? items, string? propertyName = null) =>
        ExtractDecimals(items, propertyName).Sum();

    public static decimal Avg(IEnumerable? items, string? propertyName = null)
    {
        var values = ExtractDecimals(items, propertyName);
        return values.Count == 0 ? 0m : values.Average();
    }

    public static decimal Min(IEnumerable? items, string? propertyName = null)
    {
        var values = ExtractDecimals(items, propertyName);
        return values.Count == 0 ? 0m : values.Min();
    }

    public static decimal Max(IEnumerable? items, string? propertyName = null)
    {
        var values = ExtractDecimals(items, propertyName);
        return values.Count == 0 ? 0m : values.Max();
    }

    public static int Count(IEnumerable? items)
    {
        if (items is null)
        {
            return 0;
        }

        var count = 0;
        foreach (var _ in items)
        {
            count++;
        }

        return count;
    }

    public static ScriptArray GroupBy(IEnumerable? items, string propertyName)
    {
        var groups = new Dictionary<string, ScriptArray>(StringComparer.Ordinal);
        if (items is not null)
        {
            foreach (var item in items)
            {
                var keyVal = ReadProperty(item, propertyName)?.ToString() ?? string.Empty;
                if (!groups.TryGetValue(keyVal, out var bucket))
                {
                    bucket = [];
                    groups[keyVal] = bucket;
                }

                bucket.Add(item);
            }
        }

        var result = new ScriptArray(groups.Count);
        foreach (var (key, bucket) in groups)
        {
            result.Add(new ScriptObject { ["key"] = key, ["items"] = bucket });
        }

        return result;
    }

    public static string FormatNumber(object? value, int decimals = 2, string? locale = null) =>
        ScribanFormatAndGraphicFunctions.FormatNumber(value, decimals, locale);

    public static string FormatCurrency(object? value, string currencyCode = "THB", string? locale = null) =>
        ScribanFormatAndGraphicFunctions.FormatCurrency(value, currencyCode, locale);

    public static string FormatDate(object? value, string pattern = "dd/MM/yyyy", string? locale = null, string? timeZone = null) =>
        ScribanFormatAndGraphicFunctions.FormatDate(value, pattern, locale, timeZone);

    public static string BahtText(object? value) =>
        ScribanFormatAndGraphicFunctions.BahtText(value);

    public static string NumberToWords(object? value, string? locale = null) =>
        ScribanFormatAndGraphicFunctions.NumberToWords(value, locale);

    public static string DefaultValue(object? value, object? fallback) =>
        ScribanFormatAndGraphicFunctions.DefaultValue(value, fallback);

    public static string QrCode(string? text, int sizePx = 128) =>
        ScribanFormatAndGraphicFunctions.QrCode(text, sizePx);

    public static string Barcode(string? text, string symbology = "CODE_128", int width = 240, int height = 64) =>
        ScribanFormatAndGraphicFunctions.Barcode(text, symbology, width, height);

    private static void RegisterFilterFunctions(ScriptObject root, string defaultLocale, string defaultTimeZone)
    {
        root.Import("sum", new Func<IEnumerable?, string?, decimal>(Sum));
        root.Import("avg", new Func<IEnumerable?, string?, decimal>(Avg));
        root.Import("min", new Func<IEnumerable?, string?, decimal>(Min));
        root.Import("max", new Func<IEnumerable?, string?, decimal>(Max));
        root.Import("count", new Func<IEnumerable?, int>(Count));
        root.Import("group_by", new Func<IEnumerable?, string, ScriptArray>(GroupBy));
        root.Import("format_number", new Func<object?, int, string?, string>((v, d, l) => FormatNumber(v, d, l ?? defaultLocale)));
        root.Import("format_currency", new Func<object?, string, string?, string>((v, c, l) => FormatCurrency(v, c, l ?? defaultLocale)));
        root.Import("format_date", new Func<object?, string, string?, string?, string>((v, p, l, tz) => FormatDate(v, p, l ?? defaultLocale, tz ?? defaultTimeZone)));
        root.Import("baht_text", new Func<object?, string>(BahtText));
        root.Import("number_to_words", new Func<object?, string?, string>((v, l) => NumberToWords(v, l ?? defaultLocale)));
        root.Import("default", new Func<object?, object?, string>(DefaultValue));
        root.Import("qrcode", new Func<string?, int, string>(QrCode));
        root.Import("barcode", new Func<string?, string, int, int, string>(Barcode));
    }

    private static object? ConvertToScribanValue(object? value) =>
        value switch
        {
            null => null,
            string s => ThaiTextNormalizer.NormalizeToNfc(s),
            IReadOnlyDictionary<string, object?> dict => ConvertDictionary(dict),
            IReadOnlyList<object?> list => ConvertList(list),
            _ => value,
        };

    private static ScriptObject ConvertDictionary(IReadOnlyDictionary<string, object?> dict)
    {
        var obj = new ScriptObject();
        foreach (var (k, v) in dict)
        {
            obj[k] = ConvertToScribanValue(v);
        }

        return obj;
    }

    private static ScriptArray ConvertList(IReadOnlyList<object?> list)
    {
        var arr = new ScriptArray(list.Count);
        foreach (var item in list)
        {
            arr.Add(ConvertToScribanValue(item));
        }

        return arr;
    }

    private static List<decimal> ExtractDecimals(IEnumerable? items, string? propertyName)
    {
        var values = new List<decimal>();
        if (items is null)
        {
            return values;
        }

        foreach (var item in items)
        {
            var raw = string.IsNullOrWhiteSpace(propertyName) ? item : ReadProperty(item, propertyName);
            if (ScribanFormatAndGraphicFunctions.TryConvertDecimal(raw, out var dec))
            {
                values.Add(dec);
            }
        }

        return values;
    }

    private static object? ReadProperty(object? item, string propertyName) =>
        item switch
        {
            ScriptObject so => so.TryGetValue(propertyName, out var val) ? val : null,
            IReadOnlyDictionary<string, object?> dict => dict.TryGetValue(propertyName, out var val) ? val : null,
            _ => null,
        };
}
