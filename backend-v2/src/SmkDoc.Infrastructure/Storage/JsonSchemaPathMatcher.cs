using System.Text.Json;

namespace SmkDoc.Infrastructure.Storage;

internal static class JsonSchemaPathMatcher
{
    public static bool IsDeclared(JsonElement root, string variablePath)
    {
        var segments = variablePath.Split('.', StringSplitOptions.RemoveEmptyEntries);
        var ctx = new WalkContext(root, segments, new HashSet<string>(StringComparer.Ordinal));
        return IsPathDeclared(ctx, root, 0);
    }

    private static bool IsPathDeclared(WalkContext ctx, JsonElement current, int index)
    {
        if (index >= ctx.Segments.Length)
        {
            return true;
        }

        if (current.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (MatchesLocalRef(ctx, current, index)
            || MatchesCombinators(ctx, current, index)
            || MatchesProperty(ctx, current, index)
            || MatchesArrayItems(ctx, current, index))
        {
            return true;
        }

        return MatchesAdditionalProperties(ctx, current, index);
    }

    private static bool MatchesLocalRef(WalkContext ctx, JsonElement current, int index)
    {
        if (!current.TryGetProperty("$ref", out var refProp) || refProp.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        var refPointer = refProp.GetString();
        if (string.IsNullOrEmpty(refPointer)
            || !TryResolveLocalRef(ctx.Root, refPointer, out var target)
            || !ctx.VisitedRefs.Add(refPointer))
        {
            return false;
        }

        try
        {
            return IsPathDeclared(ctx, target, index);
        }
        finally
        {
            ctx.VisitedRefs.Remove(refPointer);
        }
    }

    private static bool MatchesCombinators(WalkContext ctx, JsonElement current, int index)
    {
        ReadOnlySpan<string> combinators = ["allOf", "anyOf", "oneOf"];
        foreach (var combinator in combinators)
        {
            if (current.TryGetProperty(combinator, out var branches)
                && branches.ValueKind == JsonValueKind.Array
                && MatchesAnyBranch(ctx, branches, index))
            {
                return true;
            }
        }

        return false;
    }

    private static bool MatchesAnyBranch(WalkContext ctx, JsonElement branches, int index) =>
        branches.EnumerateArray().Any(branch => IsPathDeclared(ctx, branch, index));

    private static bool MatchesProperty(WalkContext ctx, JsonElement current, int index) =>
        current.TryGetProperty("properties", out var props)
        && props.ValueKind == JsonValueKind.Object
        && props.TryGetProperty(ctx.Segments[index], out var next)
        && IsPathDeclared(ctx, next, index + 1);

    private static bool MatchesArrayItems(WalkContext ctx, JsonElement current, int index)
    {
        if (current.TryGetProperty("items", out var items)
            && items.ValueKind == JsonValueKind.Object
            && IsPathDeclared(ctx, items, index))
        {
            return true;
        }

        return current.TryGetProperty("prefixItems", out var prefixItems)
            && prefixItems.ValueKind == JsonValueKind.Array
            && MatchesAnyBranch(ctx, prefixItems, index);
    }

    private static bool MatchesAdditionalProperties(WalkContext ctx, JsonElement current, int index)
    {
        if (!current.TryGetProperty("additionalProperties", out var addProps))
        {
            return false;
        }

        if (addProps.ValueKind == JsonValueKind.True)
        {
            return true;
        }

        return addProps.ValueKind == JsonValueKind.Object
            && IsPathDeclared(ctx, addProps, index + 1);
    }

    private static bool TryResolveLocalRef(JsonElement root, string refPointer, out JsonElement target)
    {
        target = root;
        if (!refPointer.StartsWith("#/", StringComparison.Ordinal))
        {
            return false;
        }

        foreach (var rawToken in refPointer[2..].Split('/'))
        {
            var token = rawToken.Replace("~1", "/", StringComparison.Ordinal)
                .Replace("~0", "~", StringComparison.Ordinal);

            if (target.ValueKind != JsonValueKind.Object || !target.TryGetProperty(token, out target))
            {
                return false;
            }
        }

        return true;
    }

    private readonly record struct WalkContext(JsonElement Root, string[] Segments, HashSet<string> VisitedRefs);
}
