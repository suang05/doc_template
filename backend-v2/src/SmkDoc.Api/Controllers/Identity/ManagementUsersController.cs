using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmkDoc.Api.Contracts.Common;
using SmkDoc.Api.Contracts.Identity;
using SmkDoc.Api.Security;
using SmkDoc.Application.Features.Identity.Abstractions;
using SmkDoc.Application.Features.Identity.ActivateManagementUser;
using SmkDoc.Application.Features.Identity.CreateManagementUser;
using SmkDoc.Application.Features.Identity.DeactivateManagementUser;
using SmkDoc.Application.Features.Identity.ListManagementUsers;

namespace SmkDoc.Api.Controllers.Identity;

[ApiController]
[Route("api/v1/management/users")]
[Authorize(Policy = AuthorizationPolicies.RequireSuperAdmin)]
public sealed class ManagementUsersController(ISender sender) : ControllerBase
{
    /// <summary>Lists global platform users with offset pagination and optional search.</summary>
    [HttpGet(Name = "Identity_ListManagementUsers")]
    [ProducesResponseType<PagedApiResponse<UserSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new ListManagementUsersQuery(page, pageSize, search), ct);
        return Ok(PagedApiResponse<UserSummaryDto>.From(result));
    }

    /// <summary>Creates a global platform user on the Control Plane.</summary>
    [HttpPost(Name = "Identity_CreateManagementUser")]
    [ProducesResponseType<ApiResponse<UserSummaryDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] CreateManagementUserRequest request, CancellationToken ct)
    {
        var dto = await sender.Send(
            new CreateManagementUserCommand
            {
                Email = request.Email,
                Password = request.Password,
                DisplayName = request.DisplayName,
                SystemRole = request.SystemRole,
            },
            ct);
        return Created(new Uri($"/api/v1/management/users/{dto.Id}", UriKind.Relative), new ApiResponse<UserSummaryDto>(dto));
    }

    /// <summary>Deactivates a global platform user, revoking all active refresh tokens and invalidating Tier A status cache.</summary>
    [HttpPost("{id:guid}:deactivate", Name = "Identity_DeactivateManagementUser")]
    [ProducesResponseType<ApiResponse<UserSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Deactivate(Guid id, CancellationToken ct)
    {
        var dto = await sender.Send(new DeactivateManagementUserCommand(id, User.GetRequiredUserId()), ct);
        return Ok(new ApiResponse<UserSummaryDto>(dto));
    }

    /// <summary>Re-activates a previously deactivated global platform user and invalidates Tier A status cache.</summary>
    [HttpPost("{id:guid}:activate", Name = "Identity_ActivateManagementUser")]
    [ProducesResponseType<ApiResponse<UserSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Activate(Guid id, CancellationToken ct)
    {
        var dto = await sender.Send(new ActivateManagementUserCommand(id), ct);
        return Ok(new ApiResponse<UserSummaryDto>(dto));
    }
}
