using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmkDoc.Api.Binders;
using SmkDoc.Api.Common.Responses;
using SmkDoc.Api.Constants;
using SmkDoc.Api.Contracts.Integration.DataConnections;
using SmkDoc.Api.Filters;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Modules.Integration.DataConnections.Commands.CreateDataConnection;
using SmkDoc.Application.Modules.Integration.DataConnections.Commands.DeleteDataConnection;
using SmkDoc.Application.Modules.Integration.DataConnections.Commands.UpdateDataConnection;
using SmkDoc.Application.Modules.Integration.DataConnections.DTOs;
using SmkDoc.Application.Modules.Integration.DataConnections.Queries.GetDataConnectionById;
using SmkDoc.Application.Modules.Integration.DataConnections.Queries.ListDataConnections;

namespace SmkDoc.Api.Controllers.Integration;

/// <summary>
/// Database connection definitions for dynamic template data binding.
/// Read list allowed for Developer/Admin (no secrets returned); inspection &amp; mutations require Admin via CanManageDataConnections.
/// </summary>
[ApiController]
[Route("api/v1/data-connections")]
[Authorize]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public sealed class DataConnectionsController(
    IUseCase<ListDataConnectionsQuery, List<DataConnectionResultDto>> listUseCase,
    IUseCase<GetDataConnectionByIdQuery, DataConnectionResultDto> getByIdUseCase,
    IUseCase<CreateDataConnectionCommand, DataConnectionResultDto> createUseCase,
    IUseCase<UpdateDataConnectionCommand, DataConnectionResultDto> updateUseCase,
    IUseCase<DeleteDataConnectionCommand> deleteUseCase) : ControllerBase
{
    /// <summary>List all configured database connections.</summary>
    [HttpGet]
    [Authorize(Policy = AuthorizationPolicies.CanManageDatasets)]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<DataConnectionResultDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll(CancellationToken ct)
    {
        var query = new ListDataConnectionsQuery();
        var result = await listUseCase.ExecuteAsync(query, ct);
        return Ok(new ApiResponse<IEnumerable<DataConnectionResultDto>>(result));
    }

    /// <summary>Get a specific database connection definition by its ID.</summary>
    [HttpGet("{id:guid}")]
    [Authorize(Policy = AuthorizationPolicies.CanManageDataConnections)]
    [ProducesResponseType(typeof(ApiResponse<DataConnectionResultDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById([FromRoute] Guid id, CancellationToken ct)
    {
        var query = new GetDataConnectionByIdQuery(id);
        var result = await getByIdUseCase.ExecuteAsync(query, ct);
        return Ok(new ApiResponse<DataConnectionResultDto>(result));
    }

    /// <summary>Create a new database connection definition.</summary>
    [HttpPost]
    [Idempotent]
    [Authorize(Policy = AuthorizationPolicies.CanManageDataConnections)]
    [ProducesResponseType(typeof(ApiResponse<DataConnectionResultDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create([FromBody] CreateDataConnectionRequest request, CancellationToken ct)
    {
        var command = new CreateDataConnectionCommand(request.Name, request.Provider, request.ConnectionString);
        var result = await createUseCase.ExecuteAsync(command, ct);
        return CreatedAtAction(nameof(GetById), new { id = result.Id }, new ApiResponse<DataConnectionResultDto>(result));
    }

    /// <summary>Update an existing database connection definition.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Policy = AuthorizationPolicies.CanManageDataConnections)]
    [ProducesResponseType(typeof(ApiResponse<DataConnectionResultDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status412PreconditionFailed)]
    [ProducesResponseType(StatusCodes.Status428PreconditionRequired)]
    public async Task<IActionResult> Update(
        [FromRoute] Guid id,
        [FromIfMatch] long expectedVersion,
        [FromBody] UpdateDataConnectionRequest request,
        CancellationToken ct)
    {
        var command = new UpdateDataConnectionCommand(id, request.Name, request.Provider, request.ConnectionString, expectedVersion);
        var result = await updateUseCase.ExecuteAsync(command, ct);
        return Ok(new ApiResponse<DataConnectionResultDto>(result));
    }

    /// <summary>Delete a database connection definition.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = AuthorizationPolicies.CanManageDataConnections)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status412PreconditionFailed)]
    [ProducesResponseType(StatusCodes.Status428PreconditionRequired)]
    public async Task<IActionResult> Delete(
        [FromRoute] Guid id,
        [FromIfMatch] long expectedVersion,
        CancellationToken ct)
    {
        var command = new DeleteDataConnectionCommand(id, expectedVersion);
        await deleteUseCase.ExecuteAsync(command, ct);
        return NoContent();
    }
}
