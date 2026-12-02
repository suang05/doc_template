using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmkDoc.Api.Contracts.Common;
using SmkDoc.Api.Contracts.Identity;
using SmkDoc.Api.Security;
using SmkDoc.Application.Features.Identity.Abstractions;
using SmkDoc.Application.Features.Identity.GetCurrentUser;
using SmkDoc.Application.Features.Identity.ListCurrentUserTenants;
using SmkDoc.Application.Features.Identity.Login;
using SmkDoc.Application.Features.Identity.Logout;
using SmkDoc.Application.Features.Identity.RefreshToken;

namespace SmkDoc.Api.Controllers.Identity;

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(ISender sender) : ControllerBase
{
    /// <summary>Authenticates a portal user and issues an access JWT and rotating refresh token.</summary>
    [HttpPost("login", Name = "Identity_Login")]
    [AllowAnonymous]
    [RateLimitPolicy(RateLimitPolicies.AuthLogin, permitLimit: 10, windowSeconds: 60)]
    [ProducesResponseType<ApiResponse<AuthTokensDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        var tokens = await sender.Send(new LoginCommand(request.Email, request.Password), ct);
        return Ok(new ApiResponse<AuthTokensDto>(tokens));
    }

    /// <summary>Rotates a valid refresh token and detects token reuse across the token family.</summary>
    [HttpPost("refresh", Name = "Identity_RefreshToken")]
    [AllowAnonymous]
    [RateLimitPolicy(RateLimitPolicies.AuthRefresh, permitLimit: 30, windowSeconds: 60)]
    [ProducesResponseType<ApiResponse<AuthTokensDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Refresh([FromBody] RefreshTokenRequest request, CancellationToken ct)
    {
        var tokens = await sender.Send(new RefreshTokenCommand(request.RefreshToken), ct);
        return Ok(new ApiResponse<AuthTokensDto>(tokens));
    }

    /// <summary>Revokes the refresh token family associated with the current portal session.</summary>
    [HttpPost("logout", Name = "Identity_Logout")]
    [Authorize(Policy = AuthorizationPolicies.AuthenticatedPortalUser)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout([FromBody] LogoutRequest request, CancellationToken ct)
    {
        await sender.Send(new LogoutCommand(User.GetRequiredUserId(), request.RefreshToken), ct);
        return NoContent();
    }

    /// <summary>Returns the profile of the currently authenticated portal user.</summary>
    [HttpGet("me", Name = "Identity_GetCurrentUser")]
    [Authorize(Policy = AuthorizationPolicies.AuthenticatedPortalUser)]
    [ProducesResponseType<ApiResponse<CurrentUserDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Me(CancellationToken ct)
    {
        var user = await sender.Send(new GetCurrentUserQuery(User.GetRequiredUserId()), ct);
        return Ok(new ApiResponse<CurrentUserDto>(user));
    }

    /// <summary>Lists all tenants accessible to the currently authenticated portal user.</summary>
    [HttpGet("me/tenants", Name = "Identity_ListCurrentUserTenants")]
    [Authorize(Policy = AuthorizationPolicies.AuthenticatedPortalUser)]
    [ProducesResponseType<ApiResponse<IReadOnlyList<UserTenantMembershipDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListMyTenants(CancellationToken ct)
    {
        var tenants = await sender.Send(
            new ListCurrentUserTenantsQuery(User.GetRequiredUserId(), User.IsSuperAdmin()),
            ct);
        return Ok(new ApiResponse<IReadOnlyList<UserTenantMembershipDto>>(tenants));
    }
}
