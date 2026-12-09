using System.Text.Json;
using Xunit;

namespace SmkDoc.Tests.Contracts;

public sealed class OpenApiContractParityTests
{
    private static readonly string[] MandatoryProblemStatuses = ["400", "401", "403", "404", "422", "500"];
    private static readonly string[] HttpMethods = ["get", "post", "put", "patch", "delete"];

    [Fact]
    public void Every_Api_Operation_Declares_Rfc9457_ProblemDetails_Error_Responses()
    {
        using var doc = LoadOpenApiDocument();
        var paths = doc.RootElement.GetProperty("paths");
        var violations = new List<string>();

        foreach (var pathProp in paths.EnumerateObject())
        {
            if (!pathProp.Name.StartsWith("/api/v1/", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            foreach (var (method, op) in EnumerateOperations(pathProp.Value))
            {
                var responses = op.GetProperty("responses");
                foreach (var status in MandatoryProblemStatuses)
                {
                    if (!responses.TryGetProperty(status, out var resp)
                        || !resp.TryGetProperty("content", out var content)
                        || !content.TryGetProperty("application/problem+json", out _))
                    {
                        violations.Add($"{method.ToUpperInvariant()} {pathProp.Name} missing RFC 9457 '{status}'");
                    }
                }
            }
        }

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Every_DataPlane_Operation_Requires_TenantId_Header_And_No_Phantom_Binder_QueryParams()
    {
        using var doc = LoadOpenApiDocument();
        var paths = doc.RootElement.GetProperty("paths");
        var violations = new List<string>();

        foreach (var pathProp in paths.EnumerateObject())
        {
            if (!IsDataPlanePath(pathProp.Name))
            {
                continue;
            }

            foreach (var (method, op) in EnumerateOperations(pathProp.Value))
            {
                if (!HasRequiredHeader(op, "Tenant-Id"))
                {
                    violations.Add($"{method.ToUpperInvariant()} {pathProp.Name} missing required Tenant-Id header");
                }

                if (op.TryGetProperty("parameters", out var parameters))
                {
                    foreach (var p in parameters.EnumerateArray())
                    {
                        var location = p.GetProperty("in").GetString();
                        var name = p.GetProperty("name").GetString();
                        if (string.Equals(location, "query", StringComparison.OrdinalIgnoreCase)
                            && (string.Equals(name, "expectedVersion", StringComparison.OrdinalIgnoreCase)
                                || string.Equals(name, "idempotencyKey", StringComparison.OrdinalIgnoreCase)))
                        {
                            violations.Add($"{method.ToUpperInvariant()} {pathProp.Name} exposes phantom query parameter '{name}'");
                        }
                    }
                }
            }
        }

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Mandatory_Idempotency_IfMatch_And_Binary_Contracts_Are_Declared()
    {
        using var doc = LoadOpenApiDocument();
        var paths = doc.RootElement.GetProperty("paths");

        Assert.True(HasRequiredHeader(paths.GetProperty("/api/v1/documents").GetProperty("post"), "Idempotency-Key"));
        Assert.True(HasRequiredHeader(paths.GetProperty("/api/v1/document-jobs").GetProperty("post"), "Idempotency-Key"));
        Assert.True(HasRequiredHeader(paths.GetProperty("/api/v1/templates/{id}/versions").GetProperty("post"), "If-Match"));
        Assert.True(HasRequiredHeader(paths.GetProperty("/api/v1/templates/{id}").GetProperty("put"), "If-Match"));
        Assert.True(HasRequiredHeader(paths.GetProperty("/api/v1/templates/{id}:publish").GetProperty("post"), "If-Match"));
        Assert.True(HasRequiredHeader(paths.GetProperty("/api/v1/templates/{id}:rollback").GetProperty("post"), "If-Match"));

        AssertBinaryMediaTypes(paths.GetProperty("/api/v1/documents/preview").GetProperty("post"), "application/pdf");
        AssertBinaryMediaTypes(paths.GetProperty("/api/v1/documents/{id}/download").GetProperty("get"), "application/octet-stream");
        AssertBinaryMediaTypes(paths.GetProperty("/api/v1/document-jobs/{id}/archive").GetProperty("get"), "application/zip");
        AssertBinaryMediaTypes(
            paths.GetProperty("/api/v1/templates/{id}/versions/{versionNumber}/source").GetProperty("get"),
            "text/html");
    }

    [Fact]
    public void Every_Json_Success_Response_Uses_Canonical_Data_Envelope()
    {
        using var doc = LoadOpenApiDocument();
        var paths = doc.RootElement.GetProperty("paths");
        var schemas = doc.RootElement.GetProperty("components").GetProperty("schemas");
        var violations = new List<string>();

        foreach (var pathProp in paths.EnumerateObject())
        {
            if (!pathProp.Name.StartsWith("/api/v1/", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            foreach (var (method, op) in EnumerateOperations(pathProp.Value))
            {
                var responses = op.GetProperty("responses");
                foreach (var status in new[] { "200", "201", "202" })
                {
                    if (!responses.TryGetProperty(status, out var resp)
                        || !resp.TryGetProperty("content", out var content)
                        || !content.TryGetProperty("application/json", out var jsonMedia))
                    {
                        continue;
                    }

                    var schema = ResolveSchema(jsonMedia.GetProperty("schema"), schemas);
                    if (!schema.TryGetProperty("properties", out var props) || !props.TryGetProperty("data", out _))
                    {
                        violations.Add($"{method.ToUpperInvariant()} {pathProp.Name} ({status}) does not wrap JSON payload in canonical 'data' envelope");
                    }
                }
            }
        }

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    private static void AssertBinaryMediaTypes(JsonElement operation, string expectedMediaType)
    {
        var content = operation.GetProperty("responses").GetProperty("200").GetProperty("content");
        Assert.True(content.TryGetProperty(expectedMediaType, out _), $"Expected binary media type '{expectedMediaType}'.");
        Assert.False(content.TryGetProperty("application/json", out _), "Binary stream endpoint must not advertise application/json.");
    }

    private static bool HasRequiredHeader(JsonElement operation, string headerName)
    {
        if (!operation.TryGetProperty("parameters", out var parameters))
        {
            return false;
        }

        foreach (var p in parameters.EnumerateArray())
        {
            if (string.Equals(p.GetProperty("in").GetString(), "header", StringComparison.OrdinalIgnoreCase)
                && string.Equals(p.GetProperty("name").GetString(), headerName, StringComparison.OrdinalIgnoreCase)
                && p.TryGetProperty("required", out var req)
                && req.GetBoolean())
            {
                return true;
            }
        }

        return false;
    }

    private static JsonElement ResolveSchema(JsonElement schema, JsonElement allSchemas)
    {
        if (schema.TryGetProperty("$ref", out var refProp))
        {
            var refVal = refProp.GetString() ?? string.Empty;
            const string prefix = "#/components/schemas/";
            if (refVal.StartsWith(prefix, StringComparison.Ordinal))
            {
                var name = refVal[prefix.Length..];
                if (allSchemas.TryGetProperty(name, out var resolved))
                {
                    return resolved;
                }
            }
        }

        return schema;
    }

    private static IEnumerable<(string Method, JsonElement Operation)> EnumerateOperations(JsonElement pathItem)
    {
        foreach (var method in HttpMethods)
        {
            if (pathItem.TryGetProperty(method, out var op))
            {
                yield return (method, op);
            }
        }
    }

    private static bool IsDataPlanePath(string path) =>
        path.StartsWith("/api/v1/", StringComparison.OrdinalIgnoreCase)
        && !path.StartsWith("/api/v1/management/", StringComparison.OrdinalIgnoreCase)
        && !path.StartsWith("/api/v1/auth/", StringComparison.OrdinalIgnoreCase);

    private static JsonDocument LoadOpenApiDocument()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "specs", "openapi.json");
            if (File.Exists(candidate))
            {
                return JsonDocument.Parse(File.ReadAllText(candidate));
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException("Could not locate specs/openapi.json from test output directory.");
    }
}
