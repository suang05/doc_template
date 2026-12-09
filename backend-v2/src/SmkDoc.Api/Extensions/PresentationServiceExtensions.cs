using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SmkDoc.Api.Filters;
using SmkDoc.Api.Middleware;
using SmkDoc.Api.Security;
using SmkDoc.Infrastructure.Configuration;

namespace SmkDoc.Api.Extensions;

[ExcludeFromCodeCoverage]
public static class PresentationServiceExtensions
{
    public static IServiceCollection AddPresentationKernel(this IServiceCollection services)
    {
        services.AddProblemDetails();
        services.AddExceptionHandler<GlobalExceptionHandler>();

        services.AddOptions<ForwardedHeadersOptions>()
            .Configure<IOptions<ProxyOptions>>((forwarded, proxyOpts) => ConfigureForwardedHeaders(forwarded, proxyOpts.Value));

        services.ConfigureHttpJsonOptions(options => ApiJsonOptions.Configure(options.SerializerOptions));

        services.AddControllers(options => options.Filters.Add<ETagResponseFilter>())
            .AddJsonOptions(options => ApiJsonOptions.Configure(options.JsonSerializerOptions))
            .ConfigureApiBehaviorOptions(options =>
            {
                options.InvalidModelStateResponseFactory = ProblemDetailsWriter.CreateModelStateProblemResult;
                options.SuppressMapClientErrors = true;
            });

        services.AddAuthentication(options =>
            {
                options.DefaultScheme = AuthClaimTypes.SmartScheme;
                options.DefaultAuthenticateScheme = AuthClaimTypes.SmartScheme;
                options.DefaultChallengeScheme = AuthClaimTypes.SmartScheme;
            })
            .AddPolicyScheme(AuthClaimTypes.SmartScheme, "JWT Bearer or API Key", options =>
            {
                options.ForwardDefaultSelector = context =>
                {
                    var authorization = context.Request.Headers.Authorization.ToString();
                    return authorization.StartsWith("ApiKey ", StringComparison.OrdinalIgnoreCase)
                        ? AuthClaimTypes.ApiKeyScheme
                        : JwtBearerDefaults.AuthenticationScheme;
                };
            })
            .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(
                AuthClaimTypes.ApiKeyScheme,
                _ => { })
            .AddJwtBearer();

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<AuthOptions>>((jwt, authOptions) => ConfigureJwtBearer(jwt, authOptions.Value));

        services.AddSingleton<IAuthorizationMiddlewareResultHandler, ProblemDetailsAuthorizationHandler>();

        const string superAdminRole = "SuperAdmin";
        const string tenantAdminRole = "Admin";
        const string authorRole = "Author";
        const string readWriteScope = "ReadWrite";

        services.AddAuthorizationBuilder()
            .AddPolicy(AuthorizationPolicies.AuthenticatedPortalUser, p => p
                .RequireAuthenticatedUser()
                .RequireClaim(AuthClaimTypes.AuthChannel, AuthClaimTypes.PortalJwtChannel))
            .AddPolicy(AuthorizationPolicies.RequireSuperAdmin, p => p
                .RequireClaim(AuthClaimTypes.AuthChannel, AuthClaimTypes.PortalJwtChannel)
                .RequireRole(superAdminRole))
            .AddPolicy(AuthorizationPolicies.RequireTenantAdmin, p => p
                .RequireClaim(AuthClaimTypes.AuthChannel, AuthClaimTypes.PortalJwtChannel)
                .RequireRole(tenantAdminRole, superAdminRole))
            .AddPolicy(AuthorizationPolicies.CanManageTemplates, p => p
                .RequireAssertion(ctx =>
                    HasPortalRole(ctx.User, tenantAdminRole, authorRole, superAdminRole)
                    || HasApiKeyScope(ctx.User, readWriteScope)))
            .AddPolicy(AuthorizationPolicies.CanManageDatasets, p => p
                .RequireAssertion(ctx =>
                    HasPortalRole(ctx.User, tenantAdminRole, authorRole, superAdminRole)
                    || HasApiKeyScope(ctx.User, readWriteScope)))
            .AddPolicy(AuthorizationPolicies.CanGenerateDocuments, p => p
                .RequireAssertion(ctx =>
                    HasPortalRole(ctx.User, tenantAdminRole, authorRole, "Viewer", superAdminRole)
                    || HasApiKeyScope(ctx.User, readWriteScope, "ReadOnly")));

        services.AddOpenApi("v1", options =>
        {
            options.AddDocumentTransformer<OpenApiDocumentMetadataTransformer>();
            options.AddOperationTransformer<OpenApiSecurityAndErrorsTransformer>();
        });

        return services;
    }

    private static void ConfigureForwardedHeaders(ForwardedHeadersOptions forwarded, ProxyOptions proxy)
    {
        forwarded.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        forwarded.ForwardLimit = proxy.ForwardLimit;

        foreach (var rawProxy in proxy.KnownProxies)
        {
            if (IPAddress.TryParse(rawProxy, out var ip))
            {
                forwarded.KnownProxies.Add(ip);
            }
        }

        foreach (var rawNetwork in proxy.KnownNetworks)
        {
            if (System.Net.IPNetwork.TryParse(rawNetwork, out var network))
            {
                forwarded.KnownIPNetworks.Add(network);
            }
        }
    }

    private static void ConfigureJwtBearer(JwtBearerOptions jwt, AuthOptions auth)
    {
        jwt.MapInboundClaims = false;
        jwt.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = auth.JwtIssuer,
            ValidateAudience = true,
            ValidAudience = auth.JwtAudience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            ValidateIssuerSigningKey = !string.IsNullOrWhiteSpace(auth.JwtSigningKey),
            IssuerSigningKey = string.IsNullOrWhiteSpace(auth.JwtSigningKey)
                ? null
                : new SymmetricSecurityKey(Encoding.UTF8.GetBytes(auth.JwtSigningKey)),
            NameClaimType = "sub",
            RoleClaimType = ClaimTypes.Role,
        };
        jwt.Events = new JwtBearerEvents
        {
            OnChallenge = async context =>
            {
                context.HandleResponse();
                await ProblemDetailsWriter.WriteUnauthorizedAsync(
                    context.HttpContext,
                    "Authentication credentials are missing, expired, or invalid.");
            },
        };
    }

    private static bool HasPortalRole(ClaimsPrincipal principal, params string[] roles) =>
        string.Equals(principal.FindFirstValue(AuthClaimTypes.AuthChannel), AuthClaimTypes.PortalJwtChannel, StringComparison.Ordinal)
        && roles.Any(principal.IsInRole);

    private static bool HasApiKeyScope(ClaimsPrincipal principal, params string[] scopes)
    {
        if (!principal.IsApiKeyPrincipal())
        {
            return false;
        }

        var scope = principal.FindFirstValue(AuthClaimTypes.ApiKeyScope);
        return scope is not null && scopes.Contains(scope, StringComparer.Ordinal);
    }
}
