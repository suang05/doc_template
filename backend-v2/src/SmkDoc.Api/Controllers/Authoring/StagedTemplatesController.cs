using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmkDoc.Api.Contracts.Authoring;
using SmkDoc.Api.Contracts.Common;
using SmkDoc.Api.Security;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Application.Features.Authoring.CommitStagedTemplate;
using SmkDoc.Application.Features.Authoring.DeleteStagedTemplate;
using SmkDoc.Application.Features.Authoring.GetStagedTemplate;
using SmkDoc.Application.Features.Authoring.StageTemplate;

namespace SmkDoc.Api.Controllers.Authoring;

[ApiController]
[Route("api/v1/staged-templates")]
[Authorize(Policy = AuthorizationPolicies.CanManageTemplates)]
public sealed class StagedTemplatesController(ISender sender) : ControllerBase
{
    private const long MaxTemplateMultipartBytes = 21L * 1024 * 1024;

    /// <summary>Uploads a template file to an ephemeral 30-minute staging session and extracts discovered variables.</summary>
    [HttpPost(Name = "Authoring_StageTemplate")]
    [RateLimitPolicy(RateLimitPolicies.AuthoringUpload, permitLimit: 30, windowSeconds: 60)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxTemplateMultipartBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxTemplateMultipartBytes)]
    [ProducesResponseType<ApiResponse<StagedTemplateDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Stage([FromForm] StageTemplateRequest request, CancellationToken ct)
    {
        await using var stream = request.File.OpenReadStream();
        var dto = await sender.Send(new StageTemplateCommand(request.File.FileName, stream), ct);
        return Created(
            new Uri($"/api/v1/staged-templates/{dto.StagedId}", UriKind.Relative),
            new ApiResponse<StagedTemplateDto>(dto));
    }

    /// <summary>Retrieves an active ephemeral staged template session and its extracted schema metadata.</summary>
    [HttpGet("{id:guid}", Name = "Authoring_GetStagedTemplate")]
    [ProducesResponseType<ApiResponse<StagedTemplateDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        var dto = await sender.Send(new GetStagedTemplateQuery(id), ct);
        return Ok(new ApiResponse<StagedTemplateDto>(dto));
    }

    /// <summary>Discards an ephemeral staged template session and deletes its temporary object from storage.</summary>
    [HttpDelete("{id:guid}", Name = "Authoring_DeleteStagedTemplate")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await sender.Send(new DeleteStagedTemplateCommand(id), ct);
        return NoContent();
    }

    /// <summary>Commits an ephemeral staged template into a durable Template or appends a new Draft version.</summary>
    [HttpPost("{id:guid}:commit", Name = "Authoring_CommitStagedTemplate")]
    [ProducesResponseType<ApiResponse<TemplateDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Commit(
        Guid id,
        [FromBody] CommitStagedTemplateRequest request,
        CancellationToken ct)
    {
        var dto = await sender.Send(
            new CommitStagedTemplateCommand
            {
                StagedId = id,
                TargetTemplateId = request.TargetTemplateId,
                Slug = request.Slug,
                Name = request.Name,
                Category = request.Category,
                VariableSchemaJson = request.VariableSchema?.GetRawText(),
                RenderProfile = request.RenderProfile,
                DatasetBindings = request.DatasetBindings,
            },
            ct);

        return Created(new Uri($"/api/v1/templates/{dto.Id}", UriKind.Relative), new ApiResponse<TemplateDto>(dto));
    }
}
