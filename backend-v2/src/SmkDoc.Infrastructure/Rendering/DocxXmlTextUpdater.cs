using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Wordprocessing;
using Scriban;

namespace SmkDoc.Infrastructure.Rendering;

internal static partial class DocxXmlTextUpdater
{
    public static int ComputeBlockDepthDelta(string text) =>
        BlockOpenTagRegex().Count(text) - EndTagRegex().Count(text);

    public static Match MatchForTag(string text) => ForTagRegex().Match(text);

    public static void StripOuterLoopControlTags(OpenXmlElement element)
    {
        var paragraphs = element.Descendants<Paragraph>().ToList();
        foreach (var p in paragraphs)
        {
            var text = p.InnerText;
            var forMatch = ForTagRegex().Match(text);
            if (!forMatch.Success)
            {
                continue;
            }

            ReplaceParagraphText(p, text.Remove(forMatch.Index, forMatch.Length));
            break;
        }

        for (var i = paragraphs.Count - 1; i >= 0; i--)
        {
            var p = paragraphs[i];
            var text = p.InnerText;
            var matches = EndTagRegex().Matches(text);
            if (matches.Count == 0)
            {
                continue;
            }

            var last = matches[^1];
            ReplaceParagraphText(p, text.Remove(last.Index, last.Length));
            break;
        }
    }

    public static void RenderParagraph(Paragraph paragraph, TemplateContext context, bool isPreview)
    {
        var fullText = paragraph.InnerText;
        if (string.IsNullOrEmpty(fullText) || !fullText.Contains("{{", StringComparison.Ordinal))
        {
            return;
        }

        var rendered = ScribanSandboxRunner.RenderText(fullText, context, isPreview);
        ReplaceParagraphText(paragraph, rendered);
    }

    public static void ReplaceParagraphText(Paragraph paragraph, string newText)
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

    [GeneratedRegex(@"\{\{\s*for\s+(?<var>[A-Za-z_][A-Za-z0-9_]*)\s+in\s+(?<expr>.+?)\s*\}\}", RegexOptions.Compiled, matchTimeoutMilliseconds: 500)]
    private static partial Regex ForTagRegex();

    [GeneratedRegex(@"\{\{\s*(?:for|if|case|while|capture|tablerow|with)\b", RegexOptions.Compiled, matchTimeoutMilliseconds: 500)]
    private static partial Regex BlockOpenTagRegex();

    [GeneratedRegex(@"\{\{\s*end\s*\}\}", RegexOptions.Compiled, matchTimeoutMilliseconds: 500)]
    private static partial Regex EndTagRegex();
}
