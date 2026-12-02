using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmkDoc.Api.Contracts.Common;
using SmkDoc.Api.Contracts.Identity;
using SmkDoc.Api.Security;
using SmkDoc.Application.Features.Identity.Abstractions;
using SmkDoc.Application.Features.Identity.AddTenantUser;
using SmkDoc.Application.Features.Identity.GetTenantUserById;
using SmkDoc.Application.Features.Identity.ListTenantUsers;
using SmkDoc.Application.Features.Identity.RemoveTenantUser;

namespace SmkDoc.Api.Controllers.Identity;

[ApiController]
[Route("api/v1/users")]
[Authorize(Policy = AuthorizationPolicies.RequireTenantAdmin)]
public sealed class TenantUsersController(ISender sender) : ControllerBase
{
    /// <summary>Lists members belonging to the active tenant.</summary>
    [HttpGet(Name = "Identity_ListTenantUsers")]
    [ProducesResponseType<PagedApiResponse<TenantMemberDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new ListTenantUsersQuery(page, pageSize, search), ct);
        return Ok(PagedApiResponse<TenantMemberDto>.From(result));
    }

    /// <summary>Adds an existing or newly provisioned user to the active tenant with a tenant role.</summary>
    [HttpPost(Name = "Identity_AddTenantUser")]
    [ProducesResponseType<ApiResponse<TenantMemberDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Add([FromBody] AddTenantUserRequest request, CancellationToken ct)
    {
        var dto = await sender.Send(
            new AddTenantUserCommand
            {
                Email = request.Email,
                TenantRole = request.TenantRole,
                DisplayName = request.DisplayName,
                InitialPassword = request.InitialPassword,
            },
            ct);
        return Created(new Uri($"/api/v1/users/{dto.UserId}", UriKind.Relative), new ApiResponse<TenantMemberDto>(dto));
    }

    /// <summary>Retrieves membership details for a user within the active tenant.</summary>
    [HttpGet("{id:guid}", Name = "Identity_GetTenantUserById")]
    [ProducesResponseType<ApiResponse<TenantMemberDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        var dto = await sender.Send(new GetTenantUserByIdQuery(id), ct);
        return Ok(new ApiResponse<TenantMemberDto>(dto));
    }

    /// <summary>Removes a user membership from the active tenant.</summary>
    [HttpDelete("{id:guid}", Name = "Identity_RemoveTenantUser")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Remove(Guid id, CancellationToken ct)
    {
        await sender.Send(new RemoveTenantUserCommand(id), ct);
        return NoContent();
    }
}
