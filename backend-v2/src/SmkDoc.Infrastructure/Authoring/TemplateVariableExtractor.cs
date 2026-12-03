using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using DocumentFormat.OpenXml.Packaging;
using Scriban.Syntax;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Infrastructure.Authoring;

internal static partial class TemplateVariableExtractor
{
    private static readonly HashSet<string> BuiltInSymbols = new(StringComparer.OrdinalIgnoreCase)
    {
        "string", "date", "math", "array", "object", "regex", "timespan", "html", "empty",
        "for", "tablerow", "this", "true", "false", "null",
        "sum", "avg", "min", "max", "count", "group_by",
        "format_date", "format_number", "format_currency", "number_to_words", "baht_text",
        "qrcode", "barcode", "default",
    };

    public static IReadOnlyList<string> ExtractVariables(Stream spool, TemplateFormat format)
    {
        spool.Position = 0;
        var results = format switch
        {
            TemplateFormat.Html => ExtractFromHtml(spool),
            TemplateFormat.Docx => ExtractFromDocx(spool),
            TemplateFormat.Xlsx => ExtractFromXlsx(spool),
            _ => throw new DomainValidationException($"Unsupported format '{format}'.", ErrorCodes.UnsupportedFormat),
        };

        spool.Position = 0;
        return [.. results.OrderBy(v => v, StringComparer.Ordinal)];
    }

    public static string BuildSuggestedSchemaJson(IReadOnlyList<string> variables)
    {
        var rootTree = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var path in variables)
        {
            if (path.StartsWith("datasets.", StringComparison.Ordinal) || string.Equals(path, "datasets", StringComparison.Ordinal))
            {
                continue;
            }

            InsertPath(rootTree, path.Split('.', StringSplitOptions.RemoveEmptyEntries));
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("$schema", "https://json-schema.org/draft/2020-12/schema");
            writer.WriteString("type", "object");
            WriteProperties(writer, rootTree);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
    }

    private static HashSet<string> ExtractFromHtml(Stream spool)
    {
        using var reader = new StreamReader(spool, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 65_536, leaveOpen: true);
        var html = reader.ReadToEnd();
        return ParseScribanVariables(html);
    }

    private static HashSet<string> ExtractFromDocx(Stream spool)
    {
        var collected = new HashSet<string>(StringComparer.Ordinal);
        using var doc = WordprocessingDocument.Open(spool, isEditable: false);
        var mainPart = doc.MainDocumentPart;
        if (mainPart is null)
        {
            return collected;
        }

        CollectTagsFromText(mainPart.Document?.Body?.InnerText ?? string.Empty, collected);
        foreach (var header in mainPart.HeaderParts)
        {
            CollectTagsFromText(header.Header?.InnerText ?? string.Empty, collected);
        }

        foreach (var footer in mainPart.FooterParts)
        {
            CollectTagsFromText(footer.Footer?.InnerText ?? string.Empty, collected);
        }

        return collected;
    }

    private static HashSet<string> ExtractFromXlsx(Stream spool)
    {
        var collected = new HashSet<string>(StringComparer.Ordinal);
        using var workbook = new XLWorkbook(spool);
        foreach (var worksheet in workbook.Worksheets)
        {
            foreach (var cell in worksheet.CellsUsed())
            {
                if (cell.Value.IsText)
                {
                    CollectTagsFromText(cell.GetString(), collected);
                }
            }
        }

        return collected;
    }

    private static void CollectTagsFromText(string text, HashSet<string> target)
    {
        if (string.IsNullOrEmpty(text) || !text.Contains("{{", StringComparison.Ordinal))
        {
            return;
        }

        foreach (Match match in ScribanTagRegex().Matches(text))
        {
            foreach (var variable in ParseScribanVariables(match.Value))
            {
                target.Add(variable);
            }
        }
    }

    private static HashSet<string> ParseScribanVariables(string templateText)
    {
        var parsed = Scriban.Template.Parse(templateText);
        if (parsed.HasErrors)
        {
            var msg = string.Join("; ", parsed.Messages.Select(m => m.Message));
            throw new DomainValidationException($"Template syntax error: {msg}", ErrorCodes.ValidationFailed);
        }

        var collector = new ScribanVariableCollector();
        collector.Visit(parsed.Page);
        return collector.Variables;
    }

    private static void InsertPath(Dictionary<string, object> node, string[] segments)
    {
        var current = node;
        for (var i = 0; i < segments.Length; i++)
        {
            var segment = segments[i];
            var isLeaf = i == segments.Length - 1;
            if (!current.TryGetValue(segment, out var existing))
            {
                if (isLeaf)
                {
                    current[segment] = "leaf";
                }
                else
                {
                    var child = new Dictionary<string, object>(StringComparer.Ordinal);
                    current[segment] = child;
                    current = child;
                }
            }
            else if (!isLeaf && existing is Dictionary<string, object> dict)
            {
                current = dict;
            }
            else if (!isLeaf)
            {
                var upgraded = new Dictionary<string, object>(StringComparer.Ordinal);
                current[segment] = upgraded;
                current = upgraded;
            }
        }
    }

    private static void WriteProperties(Utf8JsonWriter writer, Dictionary<string, object> node)
    {
        writer.WriteStartObject("properties");
        foreach (var (key, val) in node.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            writer.WritePropertyName(key);
            if (val is Dictionary<string, object> children && children.Count > 0)
            {
                writer.WriteStartObject();
                writer.WriteString("type", "object");
                WriteProperties(writer, children);
                writer.WriteEndObject();
            }
            else
            {
                writer.WriteStartObject();
                writer.WriteEndObject();
            }
        }

        writer.WriteEndObject();
    }

    [GeneratedRegex(@"\{\{.*?\}\}", RegexOptions.Singleline | RegexOptions.Compiled, matchTimeoutMilliseconds: 500)]
    private static partial Regex ScribanTagRegex();

    private sealed class ScribanVariableCollector : ScriptVisitor
    {
        private readonly HashSet<string> _scopedLocals = new(StringComparer.Ordinal);

        public HashSet<string> Variables { get; } = new(StringComparer.Ordinal);

        public override void Visit(ScriptForStatement node)
        {
            if (node.Iterator is not null)
            {
                Visit(node.Iterator);
            }

            string? loopVar = (node.Variable as ScriptVariableGlobal)?.Name;
            var added = loopVar is not null && _scopedLocals.Add(loopVar);
            try
            {
                if (node.Body is not null)
                {
                    Visit(node.Body);
                }
            }
            finally
            {
                if (added && loopVar is not null)
                {
                    _scopedLocals.Remove(loopVar);
                }
            }
        }

        public override void Visit(ScriptAssignExpression node)
        {
            if (node.Value is not null)
            {
                Visit(node.Value);
            }

            if (node.Target is ScriptVariableGlobal assigned && !string.IsNullOrWhiteSpace(assigned.Name))
            {
                _scopedLocals.Add(assigned.Name);
            }
        }

        public override void Visit(ScriptPipeCall node)
        {
            if (node.From is not null)
            {
                Visit(node.From);
            }

            if (node.To is ScriptFunctionCall fn)
            {
                foreach (var arg in fn.Arguments)
                {
                    Visit(arg);
                }
            }
        }

        public override void Visit(ScriptFunctionCall node)
        {
            foreach (var arg in node.Arguments)
            {
                Visit(arg);
            }
        }

        public override void Visit(ScriptMemberExpression node)
        {
            if (TryBuildMemberPath(node, out var root, out var fullPath))
            {
                RecordIfExternal(root, fullPath);
                return;
            }

            base.Visit(node);
        }

        public override void Visit(ScriptVariableGlobal node)
        {
            if (!string.IsNullOrWhiteSpace(node.Name))
            {
                RecordIfExternal(node.Name, node.Name);
            }
        }

        private void RecordIfExternal(string root, string fullPath)
        {
            if (_scopedLocals.Contains(root) || BuiltInSymbols.Contains(root))
            {
                return;
            }

            Variables.Add(fullPath);
        }

        private static bool TryBuildMemberPath(ScriptMemberExpression expr, out string root, out string fullPath)
        {
            var parts = new Stack<string>();
            ScriptExpression? cursor = expr;
            while (cursor is ScriptMemberExpression member)
            {
                if (member.Member is null || string.IsNullOrWhiteSpace(member.Member.Name))
                {
                    break;
                }

                parts.Push(member.Member.Name);
                cursor = member.Target;
            }

            if (cursor is ScriptVariableGlobal global && !string.IsNullOrWhiteSpace(global.Name))
            {
                root = global.Name;
                parts.Push(global.Name);
                fullPath = string.Join('.', parts);
                return true;
            }

            root = string.Empty;
            fullPath = string.Empty;
            return false;
        }
    }
}
