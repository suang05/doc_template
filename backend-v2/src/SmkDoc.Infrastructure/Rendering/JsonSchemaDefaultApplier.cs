using System.Text.Json;

namespace SmkDoc.Infrastructure.Rendering;

internal static class JsonSchemaDefaultApplier
{
    private const int MaxDepth = 16;

    public static void Apply(
        JsonElement schemaElement,
        JsonElement rootSchema,
        Dictionary<string, object?> target,
        Func<JsonElement, object?> valueConverter,
        int depth = 0)
    {
        if (depth >= MaxDepth || schemaElement.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        var resolved = ResolveLocalRef(schemaElement, rootSchema, depth);
        if (resolved.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        ApplyAllOf(resolved, rootSchema, target, valueConverter, depth);
        ApplyProperties(resolved, rootSchema, target, valueConverter, depth);
    }

    private static void ApplyAllOf(
        JsonElement resolved,
        JsonElement rootSchema,
        Dictionary<string, object?> target,
        Func<JsonElement, object?> valueConverter,
        int depth)
    {
        if (!resolved.TryGetProperty("allOf", out var allOf) || allOf.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var subSchema in allOf.EnumerateArray())
        {
            Apply(subSchema, rootSchema, target, valueConverter, depth + 1);
        }
    }

    private static void ApplyProperties(
        JsonElement resolved,
        JsonElement rootSchema,
        Dictionary<string, object?> target,
        Func<JsonElement, object?> valueConverter,
        int depth)
    {
        if (!resolved.TryGetProperty("properties", out var props) || props.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (var prop in props.EnumerateObject())
        {
            var propSchema = ResolveLocalRef(prop.Value, rootSchema, depth + 1);
            var hasExisting = target.TryGetValue(prop.Name, out var existing);
            if ((!hasExisting || existing is null) && TryGetDefault(propSchema, out var defaultVal))
            {
                target[prop.Name] = valueConverter(defaultVal);
            }
            else if (existing is Dictionary<string, object?> nestedObj)
            {
                Apply(propSchema, rootSchema, nestedObj, valueConverter, depth + 1);
            }
        }
    }

    private static bool TryGetDefault(JsonElement schema, out JsonElement defaultVal)
    {
        if (schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty("default", out defaultVal))
        {
            return true;
        }

        defaultVal = default;
        return false;
    }

    private static JsonElement ResolveLocalRef(JsonElement element, JsonElement rootSchema, int depth)
    {
        var current = element;
        var hops = depth;
        while (hops < MaxDepth
            && current.ValueKind == JsonValueKind.Object
            && current.TryGetProperty("$ref", out var refProp)
            && refProp.ValueKind == JsonValueKind.String)
        {
            var pointer = refProp.GetString();
            if (string.IsNullOrWhiteSpace(pointer) || !pointer.StartsWith("#/", StringComparison.Ordinal))
            {
                break;
            }

            if (!TryFollowPointer(rootSchema, pointer[2..], out var next))
            {
                break;
            }

            current = next;
            hops++;
        }

        return current;
    }

    private static bool TryFollowPointer(JsonElement root, string relativePointer, out JsonElement target)
    {
        var current = root;
        foreach (var rawSegment in relativePointer.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            var segment = rawSegment.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(segment, out var next))
            {
                target = default;
                return false;
            }

            current = next;
        }

        target = current;
        return true;
    }
}
