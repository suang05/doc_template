using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace SmkDoc.Api.Extensions;

[ExcludeFromCodeCoverage]
internal sealed class OpenApiSecurityAndErrorsTransformer : IOpenApiOperationTransformer
{
    private static readonly (string StatusCode, string Description)[] StandardErrors =
    [
        ("400", "Malformed request or missing/mismatched Tenant-Id (RFC 9457 ProblemDetails)."),
        ("401", "Authentication credentials missing, expired, or invalid (RFC 9457 ProblemDetails)."),
        ("403", "Insufficient role/scope or egress denied (RFC 9457 ProblemDetails)."),
        ("404", "Resource not found or belongs to another tenant (RFC 9457 ProblemDetails)."),
        ("409", "Domain conflict or duplicate resource (RFC 9457 ProblemDetails)."),
        ("422", "Validation or schema failure with JSON Pointer errors[] (RFC 9457 ProblemDetails)."),
        ("429", "Rate limit exceeded (RFC 9457 ProblemDetails)."),
        ("500", "Unexpected server error (RFC 9457 ProblemDetails)."),
    ];

    public Task TransformAsync(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken)
    {
        operation.Responses ??= [];

        var problemRef = new OpenApiSchemaReference(OpenApiDocumentMetadataTransformer.ProblemDetailsSchemaId, context.Document);
        foreach (var (statusCode, description) in StandardErrors)
        {
            if (!operation.Responses.ContainsKey(statusCode))
            {
                operation.Responses.Add(statusCode, new OpenApiResponse
                {
                    Description = description,
                    Content = new Dictionary<string, OpenApiMediaType>(StringComparer.Ordinal)
                    {
                        ["application/problem+json"] = new OpenApiMediaType
                        {
                            Schema = problemRef,
                        },
                    },
                });
            }
        }

        var isAnonymous = context.Description.ActionDescriptor.EndpointMetadata
            .OfType<IAllowAnonymous>()
            .Any();
        if (isAnonymous)
        {
            operation.Security = [];
        }

        var relativePath = (context.Description.RelativePath ?? string.Empty).TrimStart('/');
        if (IsDataPlanePath(relativePath))
        {
            operation.Parameters ??= [];
            if (!operation.Parameters.Any(p => string.Equals(p.Name, "Tenant-Id", StringComparison.OrdinalIgnoreCase)))
            {
                operation.Parameters.Add(new OpenApiParameter
                {
                    Name = "Tenant-Id",
                    In = ParameterLocation.Header,
                    Required = true,
                    Description = "Target tenant identifier (UUIDv7) binding Data-Plane authorization and PostgreSQL RLS scope.",
                    Schema = new OpenApiSchema
                    {
                        Type = JsonSchemaType.String,
                        Format = "uuid",
                    },
                });
            }
        }

        return Task.CompletedTask;
    }

    private static bool IsDataPlanePath(string relativePath) =>
        relativePath.StartsWith("api/v1/", StringComparison.OrdinalIgnoreCase)
        && !relativePath.StartsWith("api/v1/management/", StringComparison.OrdinalIgnoreCase)
        && !relativePath.StartsWith("api/v1/auth/", StringComparison.OrdinalIgnoreCase);
}
