using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Infrastructure.Storage;

internal static class TemplateSchemaEvaluator
{
    public static void EnsureAllVariablesDeclared(
        IReadOnlyList<string> discoveredVariables,
        string variableSchemaJson,
        IReadOnlyList<DatasetBindingDto> datasetBindings)
    {
        if (discoveredVariables.Count == 0)
        {
            return;
        }

        var declaredAliases = new HashSet<string>(datasetBindings.Select(b => b.Alias), StringComparer.Ordinal);
        using var schemaDoc = ParseSchemaDocument(variableSchemaJson);
        var undeclared = new List<FieldValidationError>();

        foreach (var variablePath in discoveredVariables)
        {
            if (IsDeclaredInDatasets(variablePath, declaredAliases)
                || IsDeclaredInJsonSchema(schemaDoc.RootElement, variablePath))
            {
                continue;
            }

            undeclared.Add(new FieldValidationError(
                "/variableSchema",
                ErrorCodes.UndeclaredTemplateVariable,
                $"Template variable '{variablePath}' is not declared in VariableSchema or DatasetBindings."));
        }

        if (undeclared.Count > 0)
        {
            throw new DomainValidationException(
                "One or more template variables are not declared in VariableSchema or DatasetBindings.",
                ErrorCodes.UndeclaredTemplateVariable,
                undeclared);
        }
    }

    public static PayloadValidationResultDto ValidatePayload(string variableSchemaJson, string payloadJson)
    {
        var schema = ParseJsonSchema(variableSchemaJson);
        var payloadNode = ParseJsonPayload(payloadJson);
        var evaluation = schema.Evaluate(payloadNode, new EvaluationOptions { OutputFormat = OutputFormat.List });

        if (evaluation.IsValid)
        {
            return new PayloadValidationResultDto { Valid = true, Errors = [] };
        }

        return new PayloadValidationResultDto
        {
            Valid = false,
            Errors = CollectSchemaErrors(evaluation),
        };
    }

    private static JsonSchema ParseJsonSchema(string variableSchemaJson)
    {
        try
        {
            return JsonSchema.FromText(string.IsNullOrWhiteSpace(variableSchemaJson) ? "{}" : variableSchemaJson);
        }
        catch (JsonException)
        {
            throw DomainValidationException.InvalidFormat("variableSchema", "VariableSchema is not valid JSON.");
        }
    }

    private static JsonNode? ParseJsonPayload(string payloadJson)
    {
        try
        {
            return JsonNode.Parse(payloadJson);
        }
        catch (JsonException)
        {
            throw DomainValidationException.InvalidFormat("payload", "Payload is not valid JSON.");
        }
    }

    private static List<ErrorDetailItem> CollectSchemaErrors(EvaluationResults evaluation)
    {
        var errors = new List<ErrorDetailItem>();
        if (evaluation.Details is not null)
        {
            foreach (var detail in evaluation.Details.Where(d => !d.IsValid && d.Errors is { Count: > 0 }))
            {
                var pointer = detail.InstanceLocation.ToString();
                if (string.IsNullOrEmpty(pointer))
                {
                    pointer = "/";
                }

                foreach (var (rule, message) in detail.Errors!)
                {
                    errors.Add(new ErrorDetailItem(pointer, ErrorCodes.SchemaValidationFailed, $"{rule}: {message}"));
                }
            }
        }

        if (errors.Count == 0)
        {
            errors.Add(new ErrorDetailItem("/", ErrorCodes.SchemaValidationFailed, "Payload failed JSON Schema validation."));
        }

        return errors;
    }

    private static JsonDocument ParseSchemaDocument(string json)
    {
        try
        {
            return JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
        }
        catch (JsonException)
        {
            throw DomainValidationException.InvalidFormat("variableSchema", "VariableSchema is not valid JSON.");
        }
    }

    private static bool IsDeclaredInDatasets(string variablePath, HashSet<string> declaredAliases)
    {
        if (!variablePath.StartsWith("datasets.", StringComparison.Ordinal))
        {
            return false;
        }

        var parts = variablePath.Split('.', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 && declaredAliases.Contains(parts[1]);
    }

    private static bool IsDeclaredInJsonSchema(JsonElement root, string variablePath)
    {
        var segments = variablePath.Split('.', StringSplitOptions.RemoveEmptyEntries);
        var current = root;

        foreach (var segment in segments)
        {
            if (current.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            if (current.TryGetProperty("properties", out var props)
                && props.ValueKind == JsonValueKind.Object
                && props.TryGetProperty(segment, out var next))
            {
                current = next;
                continue;
            }

            if (current.TryGetProperty("additionalProperties", out var addProps)
                && (addProps.ValueKind == JsonValueKind.True || addProps.ValueKind == JsonValueKind.Object))
            {
                return true;
            }

            return false;
        }

        return true;
    }
}
