using System.Text.Json;

namespace SmkDoc.Application.Common.Models;

internal static class JsonObjectValidation
{
    public static bool IsValidJsonObject(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return true;
        }

        try
        {
            using var doc = JsonDocument.Parse(raw);
            return doc.RootElement.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
