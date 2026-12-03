using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmkDoc.Api.Binders;
using SmkDoc.Api.Contracts.Common;
using SmkDoc.Api.Contracts.Integration;
using SmkDoc.Api.Security;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Application.Features.Integration.CreateDataset;
using SmkDoc.Application.Features.Integration.DeleteDataset;
using SmkDoc.Application.Features.Integration.GetDatasetById;
using SmkDoc.Application.Features.Integration.ListDatasets;
using SmkDoc.Application.Features.Integration.UpdateDataset;

namespace SmkDoc.Api.Controllers.Integration;

[ApiController]
[Route("api/v1/datasets")]
public sealed class DatasetsController(ISender sender) : ControllerBase
{
    /// <summary>Lists parameterized read-only SQL datasets belonging to the active tenant.</summary>
    [HttpGet(Name = "Integration_ListDatasets")]
    [Authorize(Policy = AuthorizationPolicies.CanGenerateDocuments)]
    [ProducesResponseType<PagedApiResponse<DatasetDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new ListDatasetsQuery(page, pageSize, search), ct);
        return Ok(PagedApiResponse<DatasetDto>.From(result));
    }

    /// <summary>Creates a new parameterized read-only SQL dataset after AST security validation.</summary>
    [HttpPost(Name = "Integration_CreateDataset")]
    [Authorize(Policy = AuthorizationPolicies.CanManageDatasets)]
    [ProducesResponseType<ApiResponse<DatasetDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] CreateDatasetRequest request, CancellationToken ct)
    {
        var dto = await sender.Send(
            new CreateDatasetCommand
            {
                DataConnectionId = request.DataConnectionId,
                Alias = request.Alias,
                Name = request.Name,
                SqlQueryTemplate = request.SqlQueryTemplate,
                ParameterSchemaJson = request.ParameterSchema?.GetRawText(),
                CacheTtlSeconds = request.CacheTtlSeconds,
            },
            ct);

        return Created(new Uri($"/api/v1/datasets/{dto.Id}", UriKind.Relative), new ApiResponse<DatasetDto>(dto));
    }

    /// <summary>Retrieves a single dataset definition by identifier.</summary>
    [HttpGet("{id:guid}", Name = "Integration_GetDatasetById")]
    [Authorize(Policy = AuthorizationPolicies.CanGenerateDocuments)]
    [ProducesResponseType<ApiResponse<DatasetDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        var dto = await sender.Send(new GetDatasetByIdQuery(id), ct);
        return Ok(new ApiResponse<DatasetDto>(dto));
    }

    /// <summary>Updates a dataset's query, connection, or cache policy using optimistic concurrency (If-Match).</summary>
    [HttpPut("{id:guid}", Name = "Integration_UpdateDataset")]
    [Authorize(Policy = AuthorizationPolicies.CanManageDatasets)]
    [ProducesResponseType<ApiResponse<DatasetDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(
        Guid id,
        [FromIfMatch] long expectedVersion,
        [FromBody] UpdateDatasetRequest request,
        CancellationToken ct)
    {
        var dto = await sender.Send(
            new UpdateDatasetCommand
            {
                DatasetId = id,
                DataConnectionId = request.DataConnectionId,
                Name = request.Name,
                SqlQueryTemplate = request.SqlQueryTemplate,
                ParameterSchemaJson = request.ParameterSchema?.GetRawText(),
                CacheTtlSeconds = request.CacheTtlSeconds,
                ExpectedVersion = expectedVersion,
            },
            ct);

        return Ok(new ApiResponse<DatasetDto>(dto));
    }

    /// <summary>Deletes a dataset belonging to the active tenant.</summary>
    [HttpDelete("{id:guid}", Name = "Integration_DeleteDataset")]
    [Authorize(Policy = AuthorizationPolicies.CanManageDatasets)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await sender.Send(new DeleteDatasetCommand(id), ct);
        return NoContent();
    }
}
