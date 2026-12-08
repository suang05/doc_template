using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using SmkDoc.Api.Binders;
using SmkDoc.Api.Contracts.Common;
using SmkDoc.Application.Common.Models;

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
        ("412", "Optimistic concurrency version mismatch (RFC 9457 ProblemDetails)."),
        ("413", "Request payload exceeds configured size limit (RFC 9457 ProblemDetails)."),
        ("415", "Unsupported request Content-Type media type (RFC 9457 ProblemDetails)."),
        ("422", "Validation or schema failure with JSON Pointer errors[] (RFC 9457 ProblemDetails)."),
        ("428", "Required If-Match concurrency precondition header missing (RFC 9457 ProblemDetails)."),
        ("429", "Rate limit exceeded (RFC 9457 ProblemDetails)."),
        ("500", "Unexpected server error (RFC 9457 ProblemDetails)."),
        ("503", "Upstream dependency temporarily unavailable (RFC 9457 ProblemDetails)."),
        ("504", "Upstream operation timed out (RFC 9457 ProblemDetails)."),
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
            EnsureHeaderParameter(
                operation,
                "Tenant-Id",
                "Target tenant identifier (UUIDv7) binding Data-Plane authorization and PostgreSQL RLS scope.",
                "uuid");
        }

        if (UsesIfMatchBinder(context))
        {
            RemoveCustomBinderParams(operation, context, typeof(IfMatchVersionModelBinder));
            EnsureHeaderParameter(
                operation,
                "If-Match",
                "Quoted entity version precondition header in the format \"v{version}\" (e.g. \"v3\").",
                null);
        }

        if (UsesIdempotencyKeyBinder(context))
        {
            RemoveCustomBinderParams(operation, context, typeof(IdempotencyKeyModelBinder));
            EnsureHeaderParameter(
                operation,
                IdempotencyKeyModelBinder.HeaderName,
                "Caller-supplied idempotency key (1..128 printable ASCII chars) deduplicating retries for 24 hours.",
                null);
        }

        AttachETagResponseHeaderIfVersioned(operation, context);
        return Task.CompletedTask;
    }

    private static void EnsureHeaderParameter(
        OpenApiOperation operation,
        string headerName,
        string description,
        string? format)
    {
        operation.Parameters ??= [];
        if (operation.Parameters.Any(p => string.Equals(p.Name, headerName, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        operation.Parameters.Add(new OpenApiParameter
        {
            Name = headerName,
            In = ParameterLocation.Header,
            Required = true,
            Description = description,
            Schema = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Format = format,
            },
        });
    }

    private static bool UsesIfMatchBinder(OpenApiOperationTransformerContext context) =>
        context.Description.ParameterDescriptions.Any(p =>
            p.BindingInfo?.BinderType == typeof(IfMatchVersionModelBinder));

    private static bool UsesIdempotencyKeyBinder(OpenApiOperationTransformerContext context) =>
        context.Description.ParameterDescriptions.Any(p =>
            p.BindingInfo?.BinderType == typeof(IdempotencyKeyModelBinder));

    private static void RemoveCustomBinderParams(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        Type binderType)
    {
        if (operation.Parameters is null)
        {
            return;
        }

        var boundNames = context.Description.ParameterDescriptions
            .Where(p => p.BindingInfo?.BinderType == binderType)
            .Select(p => p.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        for (var i = operation.Parameters.Count - 1; i >= 0; i--)
        {
            var param = operation.Parameters[i];
            if (param.In != ParameterLocation.Header
                && param.Name is not null
                && boundNames.Contains(param.Name))
            {
                operation.Parameters.RemoveAt(i);
            }
        }
    }

    private static void AttachETagResponseHeaderIfVersioned(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context)
    {
        var returnsVersioned = context.Description.SupportedResponseTypes.Any(r =>
            r.StatusCode is >= 200 and < 300
            && r.Type is { IsGenericType: true } type
            && type.GetGenericTypeDefinition() == typeof(ApiResponse<>)
            && typeof(IVersionedDto).IsAssignableFrom(type.GetGenericArguments()[0]));

        if (!returnsVersioned || operation.Responses is null)
        {
            return;
        }

        foreach (var (status, response) in operation.Responses)
        {
            if (status is not ("200" or "201") || response is not OpenApiResponse concrete)
            {
                continue;
            }

            concrete.Headers ??= new Dictionary<string, IOpenApiHeader>(StringComparer.Ordinal);
            if (!concrete.Headers.ContainsKey("ETag"))
            {
                concrete.Headers["ETag"] = new OpenApiHeader
                {
                    Description = "Current entity version in quoted format \"v{version}\" for optimistic concurrency.",
                    Schema = new OpenApiSchema { Type = JsonSchemaType.String },
                };
            }
        }
    }

    private static bool IsDataPlanePath(string relativePath) =>
        relativePath.StartsWith("api/v1/", StringComparison.OrdinalIgnoreCase)
        && !relativePath.StartsWith("api/v1/management/", StringComparison.OrdinalIgnoreCase)
        && !relativePath.StartsWith("api/v1/auth/", StringComparison.OrdinalIgnoreCase);
}
