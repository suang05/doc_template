using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmkDoc.Api.Contracts.Common;
using SmkDoc.Api.Contracts.Rendering;
using SmkDoc.Api.Security;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Application.Features.Rendering.GetGenerationLogPayload;
using SmkDoc.Application.Features.Rendering.ListGenerationLogs;

namespace SmkDoc.Api.Controllers.Rendering;

[ApiController]
[Route("api/v1/logs")]
public sealed class GenerationLogsController(ISender sender) : ControllerBase
{
    /// <summary>Lists immutable document generation telemetry logs for the active tenant using cursor pagination.</summary>
    [HttpGet(Name = "Rendering_ListGenerationLogs")]
    [Authorize(Policy = AuthorizationPolicies.CanGenerateDocuments)]
    [ProducesResponseType<CursorPagedApiResponse<GenerationLogSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] ListGenerationLogsRequest request, CancellationToken ct)
    {
        var result = await sender.Send(
            new ListGenerationLogsQuery(request.Cursor, request.Limit, request.TemplateSlug, request.Status),
            ct);
        return Ok(CursorPagedApiResponse<GenerationLogSummaryDto>.From(result));
    }

    /// <summary>Retrieves the full input variables JSON payload for a generation log (Tenant Admin only).</summary>
    [HttpGet("{id:guid}/payload", Name = "Rendering_GetGenerationLogPayload")]
    [Authorize(Policy = AuthorizationPolicies.RequireTenantAdmin)]
    [ProducesResponseType<ApiResponse<GenerationLogPayloadDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPayload(Guid id, CancellationToken ct) =>
        Ok(new ApiResponse<GenerationLogPayloadDto>(await sender.Send(new GetGenerationLogPayloadQuery(id), ct)));
}
