using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmkDoc.Api.Contracts.Common;
using SmkDoc.Api.Contracts.Identity;
using SmkDoc.Api.Security;
using SmkDoc.Application.Features.Identity.Abstractions;
using SmkDoc.Application.Features.Identity.CreateApiKey;
using SmkDoc.Application.Features.Identity.ListApiKeys;
using SmkDoc.Application.Features.Identity.RevokeApiKey;

namespace SmkDoc.Api.Controllers.Identity;

[ApiController]
[Route("api/v1/api-keys")]
[Authorize(Policy = AuthorizationPolicies.RequireTenantAdmin)]
public sealed class ApiKeysController(ISender sender) : ControllerBase
{
    /// <summary>Lists API keys belonging to the active tenant without exposing secrets.</summary>
    [HttpGet(Name = "Identity_ListApiKeys")]
    [ProducesResponseType<PagedApiResponse<ApiKeySummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new ListApiKeysQuery(page, pageSize), ct);
        return Ok(PagedApiResponse<ApiKeySummaryDto>.From(result));
    }

    /// <summary>Issues a new M2M API key for the active tenant and returns the plaintext secret once.</summary>
    [HttpPost(Name = "Identity_CreateApiKey")]
    [ProducesResponseType<ApiResponse<CreatedApiKeyDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] CreateApiKeyRequest request, CancellationToken ct)
    {
        var dto = await sender.Send(
            new CreateApiKeyCommand
            {
                Name = request.Name,
                Scope = request.Scope,
                ExpiresAt = request.ExpiresAt,
            },
            ct);
        return Created(new Uri($"/api/v1/api-keys/{dto.Id}", UriKind.Relative), new ApiResponse<CreatedApiKeyDto>(dto));
    }

    /// <summary>Revokes an API key immediately and invalidates its distributed authentication cache.</summary>
    [HttpDelete("{id:guid}", Name = "Identity_RevokeApiKey")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Revoke(Guid id, CancellationToken ct)
    {
        await sender.Send(new RevokeApiKeyCommand(id), ct);
        return NoContent();
    }
}
