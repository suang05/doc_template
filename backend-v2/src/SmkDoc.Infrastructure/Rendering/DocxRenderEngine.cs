using System.Collections;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Scriban;
using Scriban.Runtime;
using SmkDoc.Application.Features.Rendering.Abstractions;

namespace SmkDoc.Infrastructure.Rendering;

public sealed partial class DocxRenderEngine : IRenderEngine
{
    private const int CopyBufferSize = 65_536;

    public string SupportedFormat => "Docx";

    public async Task RenderAsync(RenderEngineInput input, Stream destination, CancellationToken ct)
    {
        if (input.TemplateStream.CanSeek)
        {
            input.TemplateStream.Position = 0;
        }

        await input.TemplateStream.CopyToAsync(destination, CopyBufferSize, ct);
        destination.Position = 0;

        var context = ScribanSandboxRunner.CreateContext(input.BoundData, input.EffectiveProfile);
        var isPreview = input.BoundData.StrictVariables;

        using (var doc = WordprocessingDocument.Open(destination, isEditable: true))
        {
            var mainPart = doc.MainDocumentPart;
            if (mainPart?.Document?.Body is not null)
            {
                ProcessContainer(mainPart.Document.Body, context, isPreview);
                mainPart.Document.Save();
            }

            if (mainPart is not null)
            {
                foreach (var header in mainPart.HeaderParts.Select(h => h.Header).OfType<Header>())
                {
                    ProcessContainer(header, context, isPreview);
                    header.Save();
                }

                foreach (var footer in mainPart.FooterParts.Select(f => f.Footer).OfType<Footer>())
                {
                    ProcessContainer(footer, context, isPreview);
                    footer.Save();
                }
            }
        }

        destination.Position = 0;
    }

    private static void ProcessContainer(OpenXmlElement container, TemplateContext context, bool isPreview)
    {
        foreach (var table in container.Descendants<Table>().ToList())
        {
            ExpandTableLoops(table, context, isPreview);
        }

        ExpandParagraphLoops(container, context, isPreview);

        foreach (var paragraph in container.Descendants<Paragraph>().ToList())
        {
            RenderParagraph(paragraph, context, isPreview);
        }
    }

    private static void ExpandTableLoops(Table table, TemplateContext context, bool isPreview)
    {
        var rows = table.Elements<TableRow>().ToList();
        var i = 0;
        while (i < rows.Count)
        {
            var startMatch = ForTagRegex().Match(rows[i].InnerText);
            if (!startMatch.Success)
            {
                i++;
                continue;
            }

            var endIdx = FindClosingRowIndex(rows, i);
            if (endIdx < 0)
            {
                i++;
                continue;
            }

            ExpandRowBlock(new RowLoopSpec(table, rows, i, endIdx, startMatch), context, isPreview);
            rows = [.. table.Elements<TableRow>()];
        }
    }

    private static int FindClosingRowIndex(List<TableRow> rows, int startIdx)
    {
        for (var j = startIdx; j < rows.Count; j++)
        {
            if (EndTagRegex().IsMatch(rows[j].InnerText))
            {
                return j;
            }
        }

        return -1;
    }

    private static void ExpandRowBlock(RowLoopSpec spec, TemplateContext context, bool isPreview)
    {
        var loopVar = spec.StartMatch.Groups["var"].Value;
        var collectionExpr = spec.StartMatch.Groups["expr"].Value.Trim();
        var items = EvaluateCollection(collectionExpr, context, isPreview);
        var anchor = spec.Rows[spec.StartIdx];
        var sameRowBlock = spec.StartIdx == spec.EndIdx;
        var templateRows = sameRowBlock
            ? [spec.Rows[spec.StartIdx]]
            : spec.Rows.GetRange(spec.StartIdx + 1, spec.EndIdx - spec.StartIdx - 1);

        foreach (var item in items)
        {
            var scope = new ScriptObject { [loopVar] = item };
            context.PushGlobal(scope);
            try
            {
                foreach (var tplRow in templateRows)
                {
                    var clone = (TableRow)tplRow.CloneNode(deep: true);
                    StripLoopControlTags(clone);
                    foreach (var p in clone.Descendants<Paragraph>())
                    {
                        RenderParagraph(p, context, isPreview);
                    }

                    spec.Table.InsertBefore(clone, anchor);
                }
            }
            finally
            {
                context.PopGlobal();
            }
        }

        for (var k = spec.StartIdx; k <= spec.EndIdx; k++)
        {
            spec.Rows[k].Remove();
        }
    }

    private readonly record struct RowLoopSpec(Table Table, List<TableRow> Rows, int StartIdx, int EndIdx, Match StartMatch);

    private static void ExpandParagraphLoops(OpenXmlElement container, TemplateContext context, bool isPreview)
    {
        var children = container.ChildElements.OfType<Paragraph>().ToList();
        var i = 0;
        while (i < children.Count)
        {
            var startMatch = ForTagRegex().Match(children[i].InnerText);
            if (!startMatch.Success)
            {
                i++;
                continue;
            }

            var endIdx = children.FindIndex(i + 1, p => EndTagRegex().IsMatch(p.InnerText));
            if (endIdx < 0)
            {
                i++;
                continue;
            }

            var loopVar = startMatch.Groups["var"].Value;
            var items = EvaluateCollection(startMatch.Groups["expr"].Value.Trim(), context, isPreview);
            var bodyParagraphs = children.GetRange(i + 1, endIdx - i - 1);
            var anchor = children[i];

            foreach (var item in items)
            {
                var scope = new ScriptObject { [loopVar] = item };
                context.PushGlobal(scope);
                try
                {
                    foreach (var bodyP in bodyParagraphs)
                    {
                        var clone = (Paragraph)bodyP.CloneNode(deep: true);
                        RenderParagraph(clone, context, isPreview);
                        container.InsertBefore(clone, anchor);
                    }
                }
                finally
                {
                    context.PopGlobal();
                }
            }

            for (var k = i; k <= endIdx; k++)
            {
                children[k].Remove();
            }

            children = [.. container.ChildElements.OfType<Paragraph>()];
        }
    }

    private static void StripLoopControlTags(OpenXmlElement element)
    {
        foreach (var p in element.Descendants<Paragraph>())
        {
            var text = p.InnerText;
            if (!ForTagRegex().IsMatch(text) && !EndTagRegex().IsMatch(text))
            {
                continue;
            }

            var cleaned = EndTagRegex().Replace(ForTagRegex().Replace(text, string.Empty), string.Empty);
            ReplaceParagraphText(p, cleaned);
        }
    }

    private static void RenderParagraph(Paragraph paragraph, TemplateContext context, bool isPreview)
    {
        var fullText = paragraph.InnerText;
        if (string.IsNullOrEmpty(fullText) || !fullText.Contains("{{", StringComparison.Ordinal))
        {
            return;
        }

        var rendered = ScribanSandboxRunner.RenderText(fullText, context, isPreview);
        ReplaceParagraphText(paragraph, rendered);
    }

    private static void ReplaceParagraphText(Paragraph paragraph, string newText)
    {
        var runs = paragraph.Elements<Run>().ToList();
        if (runs.Count == 0)
        {
            var newRun = new Run();
            newRun.AppendChild(new Text(newText) { Space = SpaceProcessingModeValues.Preserve });
            paragraph.AppendChild(newRun);
            return;
        }

        var firstRun = runs[0];
        var runProps = firstRun.RunProperties?.CloneNode(deep: true);
        firstRun.RemoveAllChildren();
        if (runProps is not null)
        {
            firstRun.AppendChild(runProps);
        }

        firstRun.AppendChild(new Text(newText) { Space = SpaceProcessingModeValues.Preserve });
        for (var i = 1; i < runs.Count; i++)
        {
            runs[i].Remove();
        }
    }

    private static List<object?> EvaluateCollection(string expression, TemplateContext context, bool isPreview)
    {
        var val = ScribanSandboxRunner.EvaluateExpression(expression, context, isPreview);
        if (val is IEnumerable enumerable and not string)
        {
            return [.. enumerable.Cast<object?>()];
        }

        return [];
    }

    [GeneratedRegex(@"\{\{\s*for\s+(?<var>[A-Za-z_][A-Za-z0-9_]*)\s+in\s+(?<expr>.+?)\s*\}\}", RegexOptions.Compiled, matchTimeoutMilliseconds: 500)]
    private static partial Regex ForTagRegex();

    [GeneratedRegex(@"\{\{\s*end\s*\}\}", RegexOptions.Compiled, matchTimeoutMilliseconds: 500)]
    private static partial Regex EndTagRegex();
}
