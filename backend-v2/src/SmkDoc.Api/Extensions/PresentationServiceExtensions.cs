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

        services.AddControllers(options => options.Filters.Add<ETagResponseFilter>())
            .AddJsonOptions(options =>
            {
                options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
                options.JsonSerializerOptions.RespectNullableAnnotations = true;
                options.JsonSerializerOptions.MaxDepth = 32;
                options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
                options.JsonSerializerOptions.NumberHandling = JsonNumberHandling.Strict;
                options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(AuthorizationPolicies.RequireSuperAdmin, p => p.RequireRole("SuperAdmin"))
            .AddPolicy(AuthorizationPolicies.RequireTenantAdmin, p => p.RequireRole("Admin", "SuperAdmin"))
            .AddPolicy(AuthorizationPolicies.CanManageTemplates, p => p.RequireRole("Admin", "Author", "SuperAdmin"))
            .AddPolicy(AuthorizationPolicies.CanManageDatasets, p => p.RequireRole("Admin", "Author", "SuperAdmin"))
            .AddPolicy(AuthorizationPolicies.CanGenerateDocuments, p => p.RequireRole("Admin", "Author", "Viewer", "SuperAdmin"));

        services.AddOpenApi("v1", options =>
        {
            options.AddOperationTransformer<OpenApiSecurityAndErrorsTransformer>();
        });

        return services;
    }
}
