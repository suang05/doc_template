using System.Text.RegularExpressions;
using ClosedXML.Excel;
using Scriban;
using Scriban.Runtime;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Domain.Rendering;
using SmkDoc.Infrastructure.Storage;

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
            await XlsxCellWriter.ExportFirstSheetCsvAsync(workbook.Worksheets.First(), destination, ct);
            return;
        }

        if (destination.CanSeek && destination.CanRead)
        {
            workbook.SaveAs(destination);
            destination.Position = 0;
            return;
        }

        await using var spool = new HybridSpoolStream();
        workbook.SaveAs(spool);
        spool.Position = 0;
        await spool.CopyToAsync(destination, ct);
    }

    private static void ProcessWorksheet(IXLWorksheet worksheet, TemplateContext context, bool isPreview)
    {
        ExpandRowLoops(worksheet, context, isPreview);

        foreach (var cell in worksheet.CellsUsed().Where(c => !c.HasFormula && c.Value.IsText).ToList())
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
        var sameRowBlock = spec.StartRow == spec.EndRow;
        var templateRowNumbers = sameRowBlock
            ? [spec.StartRow]
            : Enumerable.Range(spec.StartRow + 1, spec.EndRow - spec.StartRow - 1).ToList();

        var templateSnapshots = templateRowNumbers
            .Select(rn => XlsxCellWriter.CaptureRowSnapshot(spec.Worksheet.Row(rn)))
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
                    ApplySnapshotToRow(spec.Worksheet.Row(cursorRow), snapshot, sameRowBlock, context, isPreview);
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

    private static void ApplySnapshotToRow(
        IXLRow targetRow,
        List<XlsxCellSnapshot> snapshot,
        bool stripOuterTags,
        TemplateContext context,
        bool isPreview)
    {
        var strippedFor = false;
        var lastEndCol = stripOuterTags ? FindLastEndTagColumn(snapshot) : -1;

        foreach (var cellSnap in snapshot)
        {
            var cell = targetRow.Cell(cellSnap.Column);
            if (!string.IsNullOrEmpty(cellSnap.NumberFormat))
            {
                cell.Style.NumberFormat.Format = cellSnap.NumberFormat;
            }

            if (cellSnap.FormulaR1C1 is not null)
            {
                cell.FormulaR1C1 = cellSnap.FormulaR1C1;
                continue;
            }

            if (cellSnap.TextValue is not null)
            {
                var text = StripCellOuterLoopTags(cellSnap, stripOuterTags, ref strippedFor, lastEndCol);
                AssignCellValue(cell, text, context, isPreview);
                continue;
            }

            cell.Value = cellSnap.LiteralValue;
        }
    }

    private static string StripCellOuterLoopTags(
        XlsxCellSnapshot cellSnap,
        bool stripOuterTags,
        ref bool strippedFor,
        int lastEndCol)
    {
        var text = cellSnap.TextValue!;
        if (!stripOuterTags)
        {
            return text;
        }

        if (!strippedFor)
        {
            var forMatch = ForTagRegex().Match(text);
            if (forMatch.Success)
            {
                text = text.Remove(forMatch.Index, forMatch.Length);
                strippedFor = true;
            }
        }

        if (cellSnap.Column == lastEndCol)
        {
            var endMatches = EndTagRegex().Matches(text);
            if (endMatches.Count > 0)
            {
                var last = endMatches[^1];
                text = text.Remove(last.Index, last.Length);
            }
        }

        return text;
    }

    private static int FindLastEndTagColumn(List<XlsxCellSnapshot> snapshot)
    {
        for (var i = snapshot.Count - 1; i >= 0; i--)
        {
            if (snapshot[i].TextValue is { } text && EndTagRegex().IsMatch(text))
            {
                return snapshot[i].Column;
            }
        }

        return -1;
    }

    private readonly record struct SheetLoopSpec(IXLWorksheet Worksheet, int StartRow, int EndRow, string LoopVar, List<object?> Items);

    private static IXLCell? FindCellMatching(IXLRow row, Regex regex) =>
        row.CellsUsed().FirstOrDefault(c => !c.HasFormula && c.Value.IsText && regex.IsMatch(c.GetString()));

    private static int FindClosingRow(IXLWorksheet worksheet, int startRow, int maxRow)
    {
        var depth = 0;
        for (var r = startRow; r <= maxRow; r++)
        {
            foreach (var cell in worksheet.Row(r).CellsUsed().Where(c => !c.HasFormula && c.Value.IsText))
            {
                var text = cell.GetString();
                depth += BlockOpenTagRegex().Count(text) - EndTagRegex().Count(text);
            }

            if (depth <= 0)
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
            XlsxCellWriter.SetTypedCellValue(cell, evaluated);
            return;
        }

        cell.Value = ScribanSandboxRunner.RenderText(rawText, context, isPreview);
    }

    private static List<object?> EvaluateCollection(string expression, TemplateContext context, bool isPreview) =>
        ScribanSandboxRunner.EvaluateBoundedCollection(expression, context, isPreview);

    [GeneratedRegex(@"\{\{\s*for\s+(?<var>[A-Za-z_][A-Za-z0-9_]*)\s+in\s+(?<expr>.+?)\s*\}\}", RegexOptions.Compiled, matchTimeoutMilliseconds: 500)]
    private static partial Regex ForTagRegex();

    [GeneratedRegex(@"\{\{\s*(?:for|if|case|while|capture|tablerow|with)\b", RegexOptions.Compiled, matchTimeoutMilliseconds: 500)]
    private static partial Regex BlockOpenTagRegex();

    [GeneratedRegex(@"\{\{\s*end\s*\}\}", RegexOptions.Compiled, matchTimeoutMilliseconds: 500)]
    private static partial Regex EndTagRegex();

    [GeneratedRegex(@"^\{\{\s*(?<expr>(?!for\b|if\b|end\b|else\b|while\b)(?:(?!\}\}|\{\{).)+?)\s*\}\}$", RegexOptions.Compiled, matchTimeoutMilliseconds: 500)]
    private static partial Regex SingleExpressionRegex();
}
