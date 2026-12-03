using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Infrastructure.Storage;

namespace SmkDoc.Infrastructure.Authoring;

public sealed class TemplateAssetIngestor(
    IStoragePort storagePort,
    TimeProvider timeProvider) : ITemplateAssetIngestor
{
    public async Task<IngestedTemplateAsset> InspectAndSpoolAsync(
        Stream source,
        string fileName,
        TemplateFormat? expectedFormat,
        CancellationToken ct)
    {
        var (format, extension, contentType) = ResolveFormat(fileName, expectedFormat);
        var spool = new HybridSpoolStream();

        try
        {
            await spool.CopyFromAsync(source, ZipSecurityScanner.MaxCompressedBytes, ct);
            if (spool.Length == 0)
            {
                throw DomainValidationException.Required(nameof(source));
            }

            if (format is TemplateFormat.Docx or TemplateFormat.Xlsx)
            {
                ZipSecurityScanner.ValidateOpenXmlArchive(spool);
            }
            else
            {
                ValidateHtmlBytes(spool);
            }

            var variables = TemplateVariableExtractor.ExtractVariables(spool, format);
            var suggestedSchema = TemplateVariableExtractor.BuildSuggestedSchemaJson(variables);
            spool.Rewind();

            return new IngestedTemplateAsset
            {
                SpoolStream = spool,
                Format = format,
                FileExtension = extension,
                ContentType = contentType,
                FileSizeBytes = spool.Length,
                Sha256Hex = spool.Sha256Hex,
                DiscoveredVariables = variables,
                SuggestedVariableSchemaJson = suggestedSchema,
                IngestedAt = timeProvider.GetUtcNow(),
            };
        }
        catch
        {
            await spool.DisposeAsync();
            throw;
        }
    }

    public async Task AuditStoredTemplateAsync(
        string storageKey,
        TemplateFormat format,
        string variableSchemaJson,
        IReadOnlyList<DatasetBindingDto> datasetBindings,
        CancellationToken ct)
    {
        await using var templateStream = await storagePort.DownloadAsync(storageKey, ct);
        var discovered = TemplateVariableExtractor.ExtractVariables(templateStream, format);
        if (discovered.Count == 0)
        {
            return;
        }

        var declaredAliases = new HashSet<string>(
            datasetBindings.Select(b => b.Alias),
            StringComparer.Ordinal);

        using var schemaDoc = ParseSchemaDocument(variableSchemaJson);
        var undeclared = new List<FieldValidationError>();

        foreach (var variablePath in discovered)
        {
            if (IsDeclaredInDatasets(variablePath, declaredAliases))
            {
                continue;
            }

            if (!IsDeclaredInJsonSchema(schemaDoc.RootElement, variablePath))
            {
                undeclared.Add(new FieldValidationError(
                    "/variableSchema",
                    ErrorCodes.UndeclaredTemplateVariable,
                    $"Template variable '{variablePath}' is not declared in VariableSchema or DatasetBindings."));
            }
        }

        if (undeclared.Count > 0)
        {
            throw new DomainValidationException(
                "One or more template variables are not declared in VariableSchema or DatasetBindings.",
                ErrorCodes.UndeclaredTemplateVariable,
                undeclared);
        }
    }

    public Task<PayloadValidationResultDto> ValidatePayloadAsync(
        string variableSchemaJson,
        string payloadJson,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        JsonSchema schema;
        try
        {
            schema = JsonSchema.FromText(string.IsNullOrWhiteSpace(variableSchemaJson) ? "{}" : variableSchemaJson);
        }
        catch (JsonException)
        {
            throw DomainValidationException.InvalidFormat("variableSchema", "VariableSchema is not valid JSON.");
        }

        JsonNode? payloadNode;
        try
        {
            payloadNode = JsonNode.Parse(payloadJson);
        }
        catch (JsonException)
        {
            throw DomainValidationException.InvalidFormat("payload", "Payload is not valid JSON.");
        }

        var evaluation = schema.Evaluate(
            payloadNode,
            new EvaluationOptions { OutputFormat = OutputFormat.List });

        if (evaluation.IsValid)
        {
            return Task.FromResult(new PayloadValidationResultDto { Valid = true, Errors = [] });
        }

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

        return Task.FromResult(new PayloadValidationResultDto { Valid = false, Errors = errors });
    }

    private static (TemplateFormat Format, string Extension, string ContentType) ResolveFormat(
        string fileName,
        TemplateFormat? expectedFormat)
    {
        var ext = Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();
        var detected = ext switch
        {
            "html" or "htm" => (TemplateFormat.Html, "html", "text/html; charset=utf-8"),
            "docx" => (TemplateFormat.Docx, "docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document"),
            "xlsx" => (TemplateFormat.Xlsx, "xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"),
            _ => throw new DomainValidationException(
                $"Unsupported template file extension '.{ext}'. Allowed: .html, .docx, .xlsx.",
                ErrorCodes.UnsupportedFormat),
        };

        if (expectedFormat is { } expected && expected != TemplateFormat.None && expected != detected.Item1)
        {
            throw new DomainValidationException(
                $"Uploaded file format '{detected.Item1}' does not match expected '{expected}'.",
                ErrorCodes.UnsupportedFormat);
        }

        return detected;
    }

    private static void ValidateHtmlBytes(Stream spool)
    {
        spool.Position = 0;
        Span<byte> probe = stackalloc byte[512];
        var read = spool.Read(probe);
        for (var i = 0; i < read; i++)
        {
            if (probe[i] == 0x00)
            {
                throw new DomainValidationException(
                    "Uploaded HTML template appears to contain binary NUL bytes.",
                    ErrorCodes.UnsupportedFormat);
            }
        }

        spool.Position = 0;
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
