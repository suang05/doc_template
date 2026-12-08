using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Scriban;
using Scriban.Runtime;
using SmkDoc.Application.Features.Rendering.Abstractions;

namespace SmkDoc.Infrastructure.Rendering;

public sealed class DocxRenderEngine : IRenderEngine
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
            DocxXmlTextUpdater.RenderParagraph(paragraph, context, isPreview);
        }
    }

    private static void ExpandTableLoops(Table table, TemplateContext context, bool isPreview)
    {
        var rows = table.Elements<TableRow>().ToList();
        var i = 0;
        while (i < rows.Count)
        {
            var startMatch = DocxXmlTextUpdater.MatchForTag(rows[i].InnerText);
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
        var depth = 0;
        for (var j = startIdx; j < rows.Count; j++)
        {
            depth += DocxXmlTextUpdater.ComputeBlockDepthDelta(rows[j].InnerText);
            if (depth <= 0)
            {
                return j;
            }
        }

        return -1;
    }

    private static int FindClosingParagraphIndex(List<Paragraph> children, int startIdx)
    {
        var depth = DocxXmlTextUpdater.ComputeBlockDepthDelta(children[startIdx].InnerText);
        if (depth <= 0)
        {
            return -1;
        }

        for (var j = startIdx + 1; j < children.Count; j++)
        {
            depth += DocxXmlTextUpdater.ComputeBlockDepthDelta(children[j].InnerText);
            if (depth <= 0)
            {
                return j;
            }
        }

        return -1;
    }

    private static void ExpandRowBlock(RowLoopSpec spec, TemplateContext context, bool isPreview)
    {
        var loopVar = spec.StartMatch.Groups["var"].Value;
        var items = EvaluateCollection(spec.StartMatch.Groups["expr"].Value.Trim(), context, isPreview);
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
                    if (sameRowBlock)
                    {
                        DocxXmlTextUpdater.StripOuterLoopControlTags(clone);
                    }

                    foreach (var p in clone.Descendants<Paragraph>())
                    {
                        DocxXmlTextUpdater.RenderParagraph(p, context, isPreview);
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
            var startMatch = DocxXmlTextUpdater.MatchForTag(children[i].InnerText);
            if (!startMatch.Success)
            {
                i++;
                continue;
            }

            var endIdx = FindClosingParagraphIndex(children, i);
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
                        DocxXmlTextUpdater.RenderParagraph(clone, context, isPreview);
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

    private static List<object?> EvaluateCollection(string expression, TemplateContext context, bool isPreview) =>
        ScribanSandboxRunner.EvaluateBoundedCollection(expression, context, isPreview);
}
