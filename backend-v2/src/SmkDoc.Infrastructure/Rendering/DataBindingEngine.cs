using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using Microsoft.Extensions.Caching.Hybrid;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Infrastructure.Caching;

namespace SmkDoc.Infrastructure.Rendering;

public sealed class DataBindingEngine(
    IDatasetExecutionPort datasetExecutionPort,
    HybridCache hybridCache) : IDataBindingEngine
{
    public async Task<BoundDataContext> BindAsync(DataBindingInput input, CancellationToken ct)
    {
        using var variablesDoc = ParseJsonObject(input.VariablesUtf8, "variables");
        var rootVariables = ConvertElementToNormalizedDictionary(variablesDoc.RootElement);

        if (!string.IsNullOrWhiteSpace(input.VariableSchemaJson))
        {
            if (!input.IsPreviewMode)
            {
                ValidateAgainstSchema(input.VariableSchemaJson, input.VariablesUtf8);
            }

            using var schemaDoc = JsonDocument.Parse(input.VariableSchemaJson);
            ApplySchemaDefaults(schemaDoc.RootElement, rootVariables);
        }

        var datasetParams = ParseOptionalParams(input.DatasetParamsUtf8);
        var datasets = await ExecuteBoundDatasetsAsync(
            input.TenantId,
            input.DatasetBindings,
            rootVariables,
            datasetParams,
            ct);

        return new BoundDataContext
        {
            RootVariables = rootVariables,
            Datasets = datasets,
            StrictVariables = input.IsPreviewMode,
        };
    }

    private static JsonDocument ParseJsonObject(ReadOnlyMemory<byte> utf8, string fieldName)
    {
        if (utf8.IsEmpty)
        {
            return JsonDocument.Parse("{}");
        }

        try
        {
            var doc = JsonDocument.Parse(utf8, new JsonDocumentOptions { MaxDepth = 16 });
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                doc.Dispose();
                throw DomainValidationException.InvalidFormat(fieldName, $"'{fieldName}' must be a JSON object.");
            }

            return doc;
        }
        catch (JsonException)
        {
            throw DomainValidationException.InvalidFormat(fieldName, $"'{fieldName}' is not valid JSON.");
        }
    }

    private static Dictionary<string, object?> ParseOptionalParams(ReadOnlyMemory<byte>? utf8)
    {
        if (utf8 is null || utf8.Value.IsEmpty)
        {
            return new Dictionary<string, object?>(StringComparer.Ordinal);
        }

        using var doc = ParseJsonObject(utf8.Value, "datasetParams");
        return ConvertElementToNormalizedDictionary(doc.RootElement);
    }

    private static void ValidateAgainstSchema(
        string schemaJson,
        ReadOnlyMemory<byte> payloadUtf8)
    {
        var schema = JsonSchema.FromText(schemaJson);
        var payloadText = payloadUtf8.IsEmpty ? "{}" : Encoding.UTF8.GetString(payloadUtf8.Span);
        var payloadNode = JsonNode.Parse(payloadText);
        var evaluation = schema.Evaluate(payloadNode, new EvaluationOptions { OutputFormat = OutputFormat.List });

        if (!evaluation.IsValid)
        {
            var errors = CollectSchemaErrors(evaluation);
            throw new DomainValidationException(
                "Variables payload failed JSON Schema validation.",
                ErrorCodes.SchemaValidationFailed,
                errors);
        }
    }

    private static List<FieldValidationError> CollectSchemaErrors(EvaluationResults evaluation)
    {
        var errors = new List<FieldValidationError>();
        if (evaluation.Details is not null)
        {
            foreach (var detail in evaluation.Details.Where(d => !d.IsValid && d.Errors is { Count: > 0 }))
            {
                var rawPointer = detail.InstanceLocation.ToString();
                var pointer = string.IsNullOrEmpty(rawPointer) ? "/variables" : $"/variables{rawPointer}";
                foreach (var (rule, message) in detail.Errors!)
                {
                    errors.Add(new FieldValidationError(pointer, ErrorCodes.SchemaValidationFailed, $"{rule}: {message}"));
                }
            }
        }

        if (errors.Count == 0)
        {
            errors.Add(new FieldValidationError("/variables", ErrorCodes.SchemaValidationFailed, "Variables failed schema validation."));
        }

        return errors;
    }

    private static void ApplySchemaDefaults(JsonElement schemaElement, Dictionary<string, object?> target)
    {
        if (schemaElement.ValueKind != JsonValueKind.Object
            || !schemaElement.TryGetProperty("properties", out var props)
            || props.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (var prop in props.EnumerateObject())
        {
            if ((!target.TryGetValue(prop.Name, out var existing) || existing is null)
                && prop.Value.TryGetProperty("default", out var defaultVal))
            {
                target[prop.Name] = ConvertJsonValue(defaultVal);
            }
            else if (existing is Dictionary<string, object?> nestedObj)
            {
                ApplySchemaDefaults(prop.Value, nestedObj);
            }
        }
    }

    private async Task<Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>>> ExecuteBoundDatasetsAsync(
        Guid tenantId,
        IReadOnlyList<DatasetBindingDto>? bindings,
        Dictionary<string, object?> rootVariables,
        Dictionary<string, object?> datasetParams,
        CancellationToken ct)
    {
        var result = new Dictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>>(StringComparer.Ordinal);
        if (bindings is null || bindings.Count == 0)
        {
            return result;
        }

        foreach (var binding in bindings)
        {
            var resolvedParams = ResolveBindingParameters(
                binding.ParameterMap ?? new Dictionary<string, string>(StringComparer.Ordinal),
                rootVariables,
                datasetParams);
            var rows = await ExecuteCachedDatasetAsync(tenantId, binding.Alias, resolvedParams, ct);
            result[binding.Alias] = rows;
        }

        return result;
    }

    private async Task<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteCachedDatasetAsync(
        Guid tenantId,
        string alias,
        Dictionary<string, object?> parameters,
        CancellationToken ct)
    {
        var descriptor = await datasetExecutionPort.FindDescriptorByAliasAsync(tenantId, alias, ct);
        if (descriptor is null || descriptor.CacheTtlSeconds <= 0)
        {
            var uncached = await datasetExecutionPort.ExecuteByAliasAsync(tenantId, alias, parameters, ct);
            return NormalizeRows(uncached.Rows);
        }

        var paramHash = ComputeParamsHash(parameters);
        var cacheKey = CacheKeys.DatasetResult(tenantId, descriptor.DatasetId, paramHash);
        var ttlSeconds = Math.Clamp(descriptor.CacheTtlSeconds, 1, 86_400);
        var cacheOptions = new HybridCacheEntryOptions
        {
            LocalCacheExpiration = TimeSpan.FromSeconds(Math.Min(30, ttlSeconds)),
            Expiration = TimeSpan.FromSeconds(ttlSeconds),
        };

        var rows = await hybridCache.GetOrCreateAsync(
            cacheKey,
            async token =>
            {
                var execResult = await datasetExecutionPort.ExecuteByAliasAsync(tenantId, alias, parameters, token);
                return NormalizeRows(execResult.Rows);
            },
            cacheOptions,
            cancellationToken: ct);

        return rows;
    }

    private static List<IReadOnlyDictionary<string, object?>> NormalizeRows(
        IReadOnlyList<IReadOnlyDictionary<string, object?>> rows)
    {
        var normalized = new List<IReadOnlyDictionary<string, object?>>(rows.Count);
        foreach (var row in rows)
        {
            var dict = new Dictionary<string, object?>(row.Count, StringComparer.Ordinal);
            foreach (var (key, val) in row)
            {
                dict[key] = val is string s ? ThaiTextNormalizer.NormalizeToNfc(s) : val;
            }

            normalized.Add(dict);
        }

        return normalized;
    }

    private static Dictionary<string, object?> ResolveBindingParameters(
        IReadOnlyDictionary<string, string> parameterMap,
        Dictionary<string, object?> rootVariables,
        Dictionary<string, object?> datasetParams)
    {
        var resolved = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (sqlParam, sourcePath) in parameterMap)
        {
            if (datasetParams.TryGetValue(sqlParam, out var direct))
            {
                resolved[sqlParam] = direct;
                continue;
            }

            resolved[sqlParam] = TryReadPath(datasetParams, sourcePath)
                ?? TryReadPath(rootVariables, sourcePath);
        }

        return resolved;
    }

    private static object? TryReadPath(Dictionary<string, object?> root, string path)
    {
        object? current = root;
        foreach (var segment in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            if (current is IReadOnlyDictionary<string, object?> dict && dict.TryGetValue(segment, out var next))
            {
                current = next;
                continue;
            }

            return null;
        }

        return current;
    }

    private static string ComputeParamsHash(Dictionary<string, object?> parameters)
    {
        var canonical = JsonSerializer.Serialize(parameters.OrderBy(kv => kv.Key, StringComparer.Ordinal));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    private static Dictionary<string, object?> ConvertElementToNormalizedDictionary(JsonElement element)
    {
        var dict = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var prop in element.EnumerateObject())
        {
            dict[prop.Name] = ConvertJsonValue(prop.Value);
        }

        return dict;
    }

    private static object? ConvertJsonValue(JsonElement element) =>
        element.ValueKind switch
        {
            JsonValueKind.String => ThaiTextNormalizer.NormalizeToNfc(element.GetString()),
            JsonValueKind.Number => element.TryGetDecimal(out var dec) ? dec : element.GetDouble(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Object => ConvertElementToNormalizedDictionary(element),
            JsonValueKind.Array => element.EnumerateArray().Select(ConvertJsonValue).ToList(),
            _ => null,
        };
}
