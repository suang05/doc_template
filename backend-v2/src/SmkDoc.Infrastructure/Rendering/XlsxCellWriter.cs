using System.Globalization;
using System.Text;
using ClosedXML.Excel;

namespace SmkDoc.Infrastructure.Rendering;

internal readonly record struct XlsxCellSnapshot(
    int Column,
    string? TextValue,
    string? FormulaR1C1,
    XLCellValue LiteralValue,
    string? NumberFormat);

internal static class XlsxCellWriter
{
    public static List<XlsxCellSnapshot> CaptureRowSnapshot(IXLRow row)
    {
        var list = new List<XlsxCellSnapshot>();
        foreach (var cell in row.CellsUsed())
        {
            var fmt = cell.Style.NumberFormat.Format;
            if (cell.HasFormula)
            {
                list.Add(new XlsxCellSnapshot(cell.Address.ColumnNumber, null, cell.FormulaR1C1, Blank.Value, fmt));
            }
            else if (cell.Value.IsText)
            {
                list.Add(new XlsxCellSnapshot(cell.Address.ColumnNumber, cell.GetString(), null, Blank.Value, fmt));
            }
            else
            {
                list.Add(new XlsxCellSnapshot(cell.Address.ColumnNumber, null, null, cell.Value, fmt));
            }
        }

        return list;
    }

    public static void SetTypedCellValue(IXLCell cell, object? value)
    {
        switch (value)
        {
            case null:
                cell.Value = Blank.Value;
                break;
            case decimal dec:
                cell.Value = dec;
                break;
            case double dbl:
                cell.Value = dbl;
                break;
            case int i:
                cell.Value = i;
                break;
            case long l:
                cell.Value = l;
                break;
            case bool b:
                cell.Value = b;
                break;
            case DateTime dt:
                cell.Value = dt;
                break;
            case DateTimeOffset dto:
                cell.Value = dto.UtcDateTime;
                break;
            default:
                cell.Value = ThaiTextNormalizer.NormalizeToNfc(value.ToString());
                break;
        }
    }

    public static async Task ExportFirstSheetCsvAsync(IXLWorksheet sheet, Stream destination, CancellationToken ct)
    {
        await using var writer = new StreamWriter(destination, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), bufferSize: 65_536, leaveOpen: true);
        var range = sheet.RangeUsed();
        if (range is null)
        {
            await writer.FlushAsync(ct);
            return;
        }

        var firstCol = range.FirstColumn().ColumnNumber();
        var lastCol = range.LastColumn().ColumnNumber();

        foreach (var row in range.Rows())
        {
            var fields = new List<string>(lastCol - firstCol + 1);
            for (var c = firstCol; c <= lastCol; c++)
            {
                var cell = row.Cell(c - firstCol + 1);
                fields.Add(EscapeCsvField(cell.GetFormattedString(CultureInfo.InvariantCulture)));
            }

            await writer.WriteLineAsync(string.Join(',', fields).AsMemory(), ct);
        }

        await writer.FlushAsync(ct);
    }

    private static string EscapeCsvField(string value)
    {
        if (!value.Contains(',', StringComparison.Ordinal)
            && !value.Contains('"', StringComparison.Ordinal)
            && !value.Contains('\n', StringComparison.Ordinal)
            && !value.Contains('\r', StringComparison.Ordinal))
        {
            return value;
        }

        return $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }
}
