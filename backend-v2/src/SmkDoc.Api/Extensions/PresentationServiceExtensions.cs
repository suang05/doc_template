using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using SmkDoc.Api.Filters;
using SmkDoc.Api.Middleware;
using SmkDoc.Api.Security;

namespace SmkDoc.Api.Extensions;

[ExcludeFromCodeCoverage]
public static class PresentationServiceExtensions
{
    public static IServiceCollection AddPresentationKernel(this IServiceCollection services)
    {
        services.AddProblemDetails();
        services.AddExceptionHandler<GlobalExceptionHandler>();

        services.ConfigureHttpJsonOptions(options => ConfigureJsonSerializer(options.SerializerOptions));

        services.AddControllers(options => options.Filters.Add<ETagResponseFilter>())
            .AddJsonOptions(options => ConfigureJsonSerializer(options.JsonSerializerOptions));

        services.AddAuthorizationBuilder()
            .AddPolicy(AuthorizationPolicies.RequireSuperAdmin, p => p.RequireRole("SuperAdmin"))
            .AddPolicy(AuthorizationPolicies.RequireTenantAdmin, p => p.RequireRole("Admin", "SuperAdmin"))
            .AddPolicy(AuthorizationPolicies.CanManageTemplates, p => p.RequireRole("Admin", "Author", "SuperAdmin"))
            .AddPolicy(AuthorizationPolicies.CanManageDatasets, p => p.RequireRole("Admin", "Author", "SuperAdmin"))
            .AddPolicy(AuthorizationPolicies.CanGenerateDocuments, p => p.RequireRole("Admin", "Author", "Viewer", "SuperAdmin"));

        services.AddOpenApi("v1", options =>
        {
            options.AddDocumentTransformer<OpenApiDocumentMetadataTransformer>();
            options.AddOperationTransformer<OpenApiSecurityAndErrorsTransformer>();
        });

        return services;
    }

    private static void ConfigureJsonSerializer(JsonSerializerOptions options)
    {
        options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.RespectNullableAnnotations = true;
        options.MaxDepth = 32;
        options.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        options.NumberHandling = JsonNumberHandling.Strict;
        options.Converters.Add(new JsonStringEnumConverter());
    }
}
