using System.Security.Claims;
using SmkDoc.Api.Security;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Identity.Abstractions;
using SmkDoc.Application.Features.Tenancy.Abstractions;

namespace SmkDoc.Api.Middleware;

public sealed partial class TenantResolutionMiddleware(
    RequestDelegate next,
    ILogger<TenantResolutionMiddleware> logger)
{
    private const string TenantIdHeader = "Tenant-Id";
    private const string ActiveTenantStatus = "Active";
    private const string ReadOnlyScope = "ReadOnly";
    private const string SuperAdminRole = "SuperAdmin";

    public async Task InvokeAsync(
        HttpContext context,
        IRequestTenantBinder tenantBinder,
        IUserMembershipReader membershipReader,
        ITenantStatusReader tenantStatusReader,
        IUserStatusReader userStatusReader)
    {
        if (context.User.Identity?.IsAuthenticated != true || IsPublicBypassPath(context.Request.Path))
        {
            await next(context);
            return;
        }

        if (context.User.IsApiKeyPrincipal())
        {
            await HandleApiKeyRequestAsync(context, tenantBinder, tenantStatusReader);
            return;
        }

        await HandlePortalRequestAsync(context, tenantBinder, membershipReader, tenantStatusReader, userStatusReader);
    }

    private async Task HandleApiKeyRequestAsync(
        HttpContext context,
        IRequestTenantBinder tenantBinder,
        ITenantStatusReader tenantStatusReader)
    {
        if (IsControlPlanePath(context.Request.Path) || IsAuthenticatedAuthPath(context.Request.Path))
        {
            await next(context);
            return;
        }

        var tenantId = ParseRequiredTenantId(context.Request.Headers);
        var keyTenantRaw = context.User.FindFirstValue(AuthClaimTypes.ApiKeyTenantId);
        if (!Guid.TryParse(keyTenantRaw, out var keyTenantId) || keyTenantId != tenantId)
        {
            throw BadRequestException.TenantContextMismatch();
        }

        var keyScope = context.User.FindFirstValue(AuthClaimTypes.ApiKeyScope);
        if (string.Equals(keyScope, ReadOnlyScope, StringComparison.Ordinal)
            && !IsReadOnlyPermittedRequest(context.Request))
        {
            throw ForbiddenException.InsufficientScope();
        }

        await EnsureTenantActiveAsync(tenantStatusReader, tenantId, context.RequestAborted);

        var keyIdRaw = context.User.FindFirstValue(AuthClaimTypes.ApiKeyId);
        var apiKeyId = Guid.TryParse(keyIdRaw, out var parsedKeyId)
            ? parsedKeyId
            : throw new UnauthorizedAccessException("Authenticated API key identifier claim is missing.");
        var prefix = context.User.FindFirstValue(AuthClaimTypes.ApiKeyPrefix) ?? "unknown";

        using var scope = tenantBinder.BeginApiKeyTenantScope(tenantId, $"apikey:{prefix}", apiKeyId);
        await next(context);
    }

    private async Task HandlePortalRequestAsync(
        HttpContext context,
        IRequestTenantBinder tenantBinder,
        IUserMembershipReader membershipReader,
        ITenantStatusReader tenantStatusReader,
        IUserStatusReader userStatusReader)
    {
        var userId = context.User.GetRequiredUserId();
        var userStatus = await userStatusReader.GetStatusAsync(userId, context.RequestAborted);
        if (userStatus is null || !userStatus.IsActive)
        {
            throw new UnauthorizedAccessException("User account is inactive or no longer exists.");
        }

        var isSuperAdmin = string.Equals(userStatus.SystemRole, SuperAdminRole, StringComparison.Ordinal);

        if (IsAuthenticatedAuthPath(context.Request.Path))
        {
            await next(context);
            return;
        }

        var callerIdentity = $"user:{context.User.GetCallerEmailOrSubject()}";
        if (IsControlPlanePath(context.Request.Path))
        {
            if (!isSuperAdmin)
            {
                await next(context);
                return;
            }

            using var controlScope = tenantBinder.BeginSuperAdminControlPlaneScope(callerIdentity, userId);
            await next(context);
            return;
        }

        var tenantId = ParseRequiredTenantId(context.Request.Headers);
        if (isSuperAdmin)
        {
            await EnsureTenantActiveAsync(tenantStatusReader, tenantId, context.RequestAborted);
            LogSuperAdminDataPlaneAccess(logger, userId, tenantId, context.Request.Path.Value ?? string.Empty);

            using var adminScope = tenantBinder.BeginSuperAdminTenantScope(tenantId, callerIdentity, userId);
            await next(context);
            return;
        }

        var role = await membershipReader.GetUserTenantRoleAsync(userId, tenantId, context.RequestAborted);
        if (string.IsNullOrWhiteSpace(role))
        {
            throw ResourceNotFoundException.ForTenant(tenantId);
        }

        await EnsureTenantActiveAsync(tenantStatusReader, tenantId, context.RequestAborted);

        context.User.AddIdentity(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Role, role),
            new Claim(AuthClaimTypes.TenantRole, role),
        ]));

        using var scope = tenantBinder.BeginUserTenantScope(tenantId, callerIdentity, userId);
        await next(context);
    }

    private static async Task EnsureTenantActiveAsync(
        ITenantStatusReader tenantStatusReader,
        Guid tenantId,
        CancellationToken ct)
    {
        var status = await tenantStatusReader.GetStatusAsync(tenantId, ct);
        if (status is null)
        {
            throw ResourceNotFoundException.ForTenant(tenantId);
        }

        if (!string.Equals(status, ActiveTenantStatus, StringComparison.Ordinal))
        {
            throw ForbiddenException.TenantSuspended();
        }
    }

    private static Guid ParseRequiredTenantId(IHeaderDictionary headers)
    {
        if (!headers.TryGetValue(TenantIdHeader, out var values)
            || values.Count != 1
            || !Guid.TryParse(values[0], out var tenantId)
            || tenantId == Guid.Empty)
        {
            throw BadRequestException.TenantContextRequired();
        }

        return tenantId;
    }

    private static bool IsPublicBypassPath(PathString path) =>
        path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments("/openapi", StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments("/scalar", StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments("/api/v1/auth/login", StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments("/api/v1/auth/refresh", StringComparison.OrdinalIgnoreCase);

    private static bool IsAuthenticatedAuthPath(PathString path) =>
        path.StartsWithSegments("/api/v1/auth", StringComparison.OrdinalIgnoreCase);

    private static bool IsControlPlanePath(PathString path) =>
        path.StartsWithSegments("/api/v1/management", StringComparison.OrdinalIgnoreCase);

    private static bool IsReadOnlyPermittedRequest(HttpRequest request)
    {
        if (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
        {
            return true;
        }

        var path = request.Path.Value ?? string.Empty;
        return path.EndsWith("/preview", StringComparison.OrdinalIgnoreCase)
            || path.Contains("/validate", StringComparison.OrdinalIgnoreCase);
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "SuperAdmin {UserId} accessed Data-Plane tenant {TenantId} at {Path}")]
    private static partial void LogSuperAdminDataPlaneAccess(
        ILogger logger,
        Guid userId,
        Guid tenantId,
        string path);
}
