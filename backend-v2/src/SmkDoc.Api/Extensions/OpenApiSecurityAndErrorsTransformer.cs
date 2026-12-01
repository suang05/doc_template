using System.Diagnostics.CodeAnalysis;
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

        foreach (var (statusCode, description) in StandardErrors)
        {
            if (!operation.Responses.ContainsKey(statusCode))
            {
                operation.Responses.Add(statusCode, new OpenApiResponse
                {
                    Description = description,
                });
            }
        }

        return Task.CompletedTask;
    }
}
