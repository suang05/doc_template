using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmkDoc.Api.Binders;
using SmkDoc.Api.Contracts.Common;
using SmkDoc.Api.Contracts.Integration;
using SmkDoc.Api.Security;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Application.Features.Integration.CreateDataConnection;
using SmkDoc.Application.Features.Integration.DeleteDataConnection;
using SmkDoc.Application.Features.Integration.GetDataConnectionById;
using SmkDoc.Application.Features.Integration.ListDataConnections;
using SmkDoc.Application.Features.Integration.TestDataConnection;
using SmkDoc.Application.Features.Integration.UpdateDataConnection;

namespace SmkDoc.Api.Controllers.Integration;

[ApiController]
[Route("api/v1/data-connections")]
[Authorize(Policy = AuthorizationPolicies.RequireTenantAdmin)]
public sealed class DataConnectionsController(ISender sender) : ControllerBase
{
    /// <summary>Lists external database connections belonging to the active tenant without exposing credentials.</summary>
    [HttpGet(Name = "Integration_ListDataConnections")]
    [ProducesResponseType<PagedApiResponse<DataConnectionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new ListDataConnectionsQuery(page, pageSize, search), ct);
        return Ok(PagedApiResponse<DataConnectionDto>.From(result));
    }

    /// <summary>Creates an encrypted external database connection for the active tenant.</summary>
    [HttpPost(Name = "Integration_CreateDataConnection")]
    [ProducesResponseType<ApiResponse<DataConnectionDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] CreateDataConnectionRequest request, CancellationToken ct)
    {
        var dto = await sender.Send(
            new CreateDataConnectionCommand
            {
                Name = request.Name,
                Provider = request.Provider,
                ConnectionString = request.ConnectionString,
            },
            ct);

        return Created(
            new Uri($"/api/v1/data-connections/{dto.Id}", UriKind.Relative),
            new ApiResponse<DataConnectionDto>(dto));
    }

    /// <summary>Retrieves metadata for a single external database connection without exposing secrets.</summary>
    [HttpGet("{id:guid}", Name = "Integration_GetDataConnectionById")]
    [ProducesResponseType<ApiResponse<DataConnectionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        var dto = await sender.Send(new GetDataConnectionByIdQuery(id), ct);
        return Ok(new ApiResponse<DataConnectionDto>(dto));
    }

    /// <summary>Updates an external database connection using optimistic concurrency (If-Match).</summary>
    [HttpPut("{id:guid}", Name = "Integration_UpdateDataConnection")]
    [ProducesResponseType<ApiResponse<DataConnectionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(
        Guid id,
        [FromIfMatch] long expectedVersion,
        [FromBody] UpdateDataConnectionRequest request,
        CancellationToken ct)
    {
        var dto = await sender.Send(
            new UpdateDataConnectionCommand
            {
                ConnectionId = id,
                Name = request.Name,
                Provider = request.Provider,
                ConnectionString = request.ConnectionString,
                IsActive = request.IsActive,
                ExpectedVersion = expectedVersion,
            },
            ct);

        return Ok(new ApiResponse<DataConnectionDto>(dto));
    }

    /// <summary>Deletes an external database connection if no datasets reference it.</summary>
    [HttpDelete("{id:guid}", Name = "Integration_DeleteDataConnection")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await sender.Send(new DeleteDataConnectionCommand(id), ct);
        return NoContent();
    }

    /// <summary>Validates egress policy, pins the resolved IP, and probes read-only database connectivity.</summary>
    [HttpPost("{id:guid}:test", Name = "Integration_TestDataConnection")]
    [RateLimitPolicy(RateLimitPolicies.IntegrationProbe, permitLimit: 20, windowSeconds: 60)]
    [ProducesResponseType<ApiResponse<ConnectivityCheckDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Test(Guid id, CancellationToken ct)
    {
        var dto = await sender.Send(new TestDataConnectionCommand(id), ct);
        return Ok(new ApiResponse<ConnectivityCheckDto>(dto));
    }
}
