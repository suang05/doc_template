using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using Scriban;
using Scriban.Runtime;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Infrastructure.Rendering;

public sealed partial class XlsxRenderEngine : IRenderEngine
{
    public string SupportedFormat => "Xlsx";

    public async Task RenderAsync(RenderEngineInput input, Stream destination, CancellationToken ct)
    {
        if (input.TemplateStream.CanSeek)
        {
            input.TemplateStream.Position = 0;
        }

        var context = ScribanSandboxRunner.CreateContext(input.BoundData, input.EffectiveProfile);
        var isPreview = input.BoundData.StrictVariables;

        using var workbook = new XLWorkbook(input.TemplateStream);
        foreach (var worksheet in workbook.Worksheets)
        {
            ProcessWorksheet(worksheet, context, isPreview);
        }

        if (input.OutputFormat == OutputFormat.Csv)
        {
            await ExportFirstSheetCsvAsync(workbook.Worksheets.First(), destination, ct);
            return;
        }

        workbook.SaveAs(destination);
        destination.Position = 0;
    }

    private static void ProcessWorksheet(IXLWorksheet worksheet, TemplateContext context, bool isPreview)
    {
        ExpandRowLoops(worksheet, context, isPreview);

        foreach (var cell in worksheet.CellsUsed().Where(c => c.Value.IsText).ToList())
        {
            var raw = cell.GetString();
            if (!raw.Contains("{{", StringComparison.Ordinal))
            {
                continue;
            }

            AssignCellValue(cell, raw, context, isPreview);
        }
    }

    private static void ExpandRowLoops(IXLWorksheet worksheet, TemplateContext context, bool isPreview)
    {
        var maxRow = worksheet.LastRowUsed()?.RowNumber() ?? 0;
        var rowNum = 1;
        while (rowNum <= maxRow)
        {
            var startCell = FindCellMatching(worksheet.Row(rowNum), ForTagRegex());
            if (startCell is null)
            {
                rowNum++;
                continue;
            }

            var endRow = FindClosingRow(worksheet, rowNum, maxRow);
            if (endRow < 0)
            {
                rowNum++;
                continue;
            }

            var match = ForTagRegex().Match(startCell.GetString());
            var loopVar = match.Groups["var"].Value;
            var items = EvaluateCollection(match.Groups["expr"].Value.Trim(), context, isPreview);
            var insertedRows = MaterializeLoopRows(new SheetLoopSpec(worksheet, rowNum, endRow, loopVar, items), context, isPreview);
            rowNum += insertedRows;
            maxRow = worksheet.LastRowUsed()?.RowNumber() ?? 0;
        }
    }

    private static int MaterializeLoopRows(SheetLoopSpec spec, TemplateContext context, bool isPreview)
    {
        var templateRowNumbers = spec.StartRow == spec.EndRow
            ? [spec.StartRow]
            : Enumerable.Range(spec.StartRow + 1, spec.EndRow - spec.StartRow - 1).ToList();

        var templateSnapshots = templateRowNumbers
            .Select(rn => CaptureRowSnapshot(spec.Worksheet.Row(rn)))
            .ToList();

        var totalRowsToDelete = spec.EndRow - spec.StartRow + 1;
        var totalInserted = spec.Items.Count * templateSnapshots.Count;

        if (totalInserted > 0)
        {
            spec.Worksheet.Row(spec.StartRow).InsertRowsAbove(totalInserted);
        }

        var cursorRow = spec.StartRow;
        foreach (var item in spec.Items)
        {
            var scope = new ScriptObject { [spec.LoopVar] = item };
            context.PushGlobal(scope);
            try
            {
                foreach (var snapshot in templateSnapshots)
                {
                    foreach (var (col, text) in snapshot)
                    {
                        var cleaned = EndTagRegex().Replace(ForTagRegex().Replace(text, string.Empty), string.Empty);
                        AssignCellValue(spec.Worksheet.Cell(cursorRow, col), cleaned, context, isPreview);
                    }

                    cursorRow++;
                }
            }
            finally
            {
                context.PopGlobal();
            }
        }

        var deleteStart = spec.StartRow + totalInserted;
        spec.Worksheet.Rows(deleteStart, deleteStart + totalRowsToDelete - 1).Delete();
        return totalInserted;
    }

    private readonly record struct SheetLoopSpec(IXLWorksheet Worksheet, int StartRow, int EndRow, string LoopVar, List<object?> Items);

    private static List<(int Col, string Text)> CaptureRowSnapshot(IXLRow row) =>
        [.. row.CellsUsed()
            .Where(c => c.Value.IsText)
            .Select(c => (c.Address.ColumnNumber, c.GetString()))];

    private static IXLCell? FindCellMatching(IXLRow row, Regex regex) =>
        row.CellsUsed().FirstOrDefault(c => c.Value.IsText && regex.IsMatch(c.GetString()));

    private static int FindClosingRow(IXLWorksheet worksheet, int startRow, int maxRow)
    {
        for (var r = startRow; r <= maxRow; r++)
        {
            if (FindCellMatching(worksheet.Row(r), EndTagRegex()) is not null)
            {
                return r;
            }
        }

        return -1;
    }

    private static void AssignCellValue(IXLCell cell, string rawText, TemplateContext context, bool isPreview)
    {
        var singleExpr = SingleExpressionRegex().Match(rawText.Trim());
        if (singleExpr.Success)
        {
            var evaluated = ScribanSandboxRunner.EvaluateExpression(singleExpr.Groups["expr"].Value, context, isPreview);
            SetTypedCellValue(cell, evaluated);
            return;
        }

        cell.Value = ScribanSandboxRunner.RenderText(rawText, context, isPreview);
    }

    private static void SetTypedCellValue(IXLCell cell, object? value)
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

    private static async Task ExportFirstSheetCsvAsync(IXLWorksheet sheet, Stream destination, CancellationToken ct)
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

    private static List<object?> EvaluateCollection(string expression, TemplateContext context, bool isPreview)
    {
        var val = ScribanSandboxRunner.EvaluateExpression(expression, context, isPreview);
        return val is IEnumerable enumerable and not string
            ? [.. enumerable.Cast<object?>()]
            : [];
    }

    [GeneratedRegex(@"\{\{\s*for\s+(?<var>[A-Za-z_][A-Za-z0-9_]*)\s+in\s+(?<expr>.+?)\s*\}\}", RegexOptions.Compiled, matchTimeoutMilliseconds: 500)]
    private static partial Regex ForTagRegex();

    [GeneratedRegex(@"\{\{\s*end\s*\}\}", RegexOptions.Compiled, matchTimeoutMilliseconds: 500)]
    private static partial Regex EndTagRegex();

    [GeneratedRegex(@"^\{\{\s*(?<expr>(?!for\b|if\b|end\b|else\b|while\b).+?)\s*\}\}$", RegexOptions.Compiled, matchTimeoutMilliseconds: 500)]
    private static partial Regex SingleExpressionRegex();
}
