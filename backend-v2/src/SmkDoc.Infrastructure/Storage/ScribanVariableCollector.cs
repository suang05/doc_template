using Scriban.Syntax;

namespace SmkDoc.Infrastructure.Storage;

internal sealed class ScribanVariableCollector : ScriptVisitor
{
    private static readonly HashSet<string> BuiltInSymbols = new(StringComparer.OrdinalIgnoreCase)
    {
        "string", "date", "math", "array", "object", "regex", "timespan", "html", "empty",
        "for", "tablerow", "this", "true", "false", "null",
        "sum", "avg", "min", "max", "count", "group_by",
        "format_date", "format_number", "format_currency", "number_to_words", "baht_text",
        "qrcode", "barcode", "default",
    };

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
