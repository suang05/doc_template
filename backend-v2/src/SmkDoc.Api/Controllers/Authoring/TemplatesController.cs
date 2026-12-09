using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmkDoc.Api.Binders;
using SmkDoc.Api.Contracts.Authoring;
using SmkDoc.Api.Contracts.Common;
using SmkDoc.Api.Filters;
using SmkDoc.Api.Security;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Application.Features.Authoring.AddTemplateVersion;
using SmkDoc.Application.Features.Authoring.CreateTemplate;
using SmkDoc.Application.Features.Authoring.DeactivateTemplate;
using SmkDoc.Application.Features.Authoring.DeleteTemplate;
using SmkDoc.Application.Features.Authoring.DownloadTemplateVersionSource;
using SmkDoc.Application.Features.Authoring.GetTemplateById;
using SmkDoc.Application.Features.Authoring.ListTemplates;
using SmkDoc.Application.Features.Authoring.ListTemplateVersions;
using SmkDoc.Application.Features.Authoring.PublishTemplateVersion;
using SmkDoc.Application.Features.Authoring.RollbackTemplateVersion;
using SmkDoc.Application.Features.Authoring.UpdateTemplate;
using SmkDoc.Application.Features.Authoring.ValidateTemplatePayload;

namespace SmkDoc.Api.Controllers.Authoring;

[ApiController]
[Route("api/v1/templates")]
public sealed class TemplatesController(ISender sender) : ControllerBase
{
    private const long MaxTemplateMultipartBytes = 21L * 1024 * 1024;

    /// <summary>Lists templates belonging to the active tenant with pagination, search, and sorting.</summary>
    [HttpGet(Name = "Authoring_ListTemplates")]
    [Authorize(Policy = AuthorizationPolicies.CanGenerateDocuments)]
    [ProducesResponseType<PagedApiResponse<TemplateSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] ListTemplatesRequest request,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new ListTemplatesQuery(request.Page, request.PageSize, request.Search, request.Category, request.Sort),
            ct);
        return Ok(PagedApiResponse<TemplateSummaryDto>.From(result));
    }

    /// <summary>Creates a new template with its initial Draft version from a direct multipart upload.</summary>
    [HttpPost(Name = "Authoring_CreateTemplate")]
    [Authorize(Policy = AuthorizationPolicies.CanManageTemplates)]
    [RateLimitPolicy(RateLimitPolicies.AuthoringUpload, permitLimit: 30, windowSeconds: 60)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxTemplateMultipartBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxTemplateMultipartBytes)]
    [ProducesResponseType<ApiResponse<TemplateDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromForm] CreateTemplateRequest request, CancellationToken ct)
    {
        await using var stream = request.File.OpenReadStream();
        var dto = await sender.Send(
            new CreateTemplateCommand
            {
                Slug = request.Slug,
                Name = request.Name,
                Category = request.Category,
                FileName = request.File.FileName,
                FileContent = stream,
                VariableSchemaJson = request.VariableSchemaJson,
            },
            ct);

        return Created(new Uri($"/api/v1/templates/{dto.Id}", UriKind.Relative), new ApiResponse<TemplateDto>(dto));
    }

    /// <summary>Retrieves a template and its append-only version history by identifier.</summary>
    [HttpGet("{id:guid}", Name = "Authoring_GetTemplateById")]
    [Authorize(Policy = AuthorizationPolicies.CanGenerateDocuments)]
    [ProducesResponseType<ApiResponse<TemplateDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        var dto = await sender.Send(new GetTemplateByIdQuery(id), ct);
        return Ok(new ApiResponse<TemplateDto>(dto));
    }

    /// <summary>Updates template metadata and optionally edits an existing Draft version using optimistic concurrency.</summary>
    [HttpPut("{id:guid}", Name = "Authoring_UpdateTemplate")]
    [Authorize(Policy = AuthorizationPolicies.CanManageTemplates)]
    [ProducesResponseType<ApiResponse<TemplateDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(
        Guid id,
        [FromIfMatch] long expectedVersion,
        [FromBody] UpdateTemplateRequest request,
        CancellationToken ct)
    {
        var dto = await sender.Send(
            new UpdateTemplateCommand
            {
                TemplateId = id,
                Name = request.Name,
                Category = request.Category,
                DraftVersionNumber = request.DraftVersionNumber,
                VariableSchemaJson = request.VariableSchema?.GetRawText(),
                RenderProfile = request.RenderProfile,
                DatasetBindings = request.DatasetBindings,
                ExpectedVersion = expectedVersion,
            },
            ct);

        return Ok(new ApiResponse<TemplateDto>(dto));
    }

    /// <summary>Deletes a template and removes its stored source objects from object storage.</summary>
    [HttpDelete("{id:guid}", Name = "Authoring_DeleteTemplate")]
    [Authorize(Policy = AuthorizationPolicies.CanManageTemplates)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await sender.Send(new DeleteTemplateCommand(id), ct);
        return NoContent();
    }

    /// <summary>Lists all versions of a template ordered from newest to oldest.</summary>
    [HttpGet("{id:guid}/versions", Name = "Authoring_ListTemplateVersions")]
    [Authorize(Policy = AuthorizationPolicies.CanGenerateDocuments)]
    [ProducesResponseType<ApiResponse<IReadOnlyList<TemplateVersionDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListVersions(Guid id, CancellationToken ct)
    {
        var versions = await sender.Send(new ListTemplateVersionsQuery(id), ct);
        return Ok(new ApiResponse<IReadOnlyList<TemplateVersionDto>>(versions));
    }

    /// <summary>Streams the raw source file (.html, .docx, or .xlsx) for a specific template version.</summary>
    [HttpGet("{id:guid}/versions/{versionNumber:int}/source", Name = "Authoring_DownloadTemplateVersionSource")]
    [Authorize(Policy = AuthorizationPolicies.CanManageTemplates)]
    [ProducesResponseType(
        typeof(FileStreamResult),
        StatusCodes.Status200OK,
        "text/html",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        "application/octet-stream")]
    public async Task<IActionResult> DownloadVersionSource(Guid id, int versionNumber, CancellationToken ct)
    {
        var binary = await sender.Send(new DownloadTemplateVersionSourceQuery(id, versionNumber), ct);
        BinaryDownloadHeaders.Apply(Response, binary, inline: false);
        return File(binary.Content, binary.ContentType);
    }

    /// <summary>Uploads a new Draft version to an existing template.</summary>
    [HttpPost("{id:guid}/versions", Name = "Authoring_AddTemplateVersion")]
    [Authorize(Policy = AuthorizationPolicies.CanManageTemplates)]
    [RateLimitPolicy(RateLimitPolicies.AuthoringUpload, permitLimit: 30, windowSeconds: 60)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxTemplateMultipartBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxTemplateMultipartBytes)]
    [ProducesResponseType<ApiResponse<TemplateVersionDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> AddVersion(
        Guid id,
        [FromIfMatch] long expectedVersion,
        [FromForm] AddTemplateVersionRequest request,
        CancellationToken ct)
    {
        await using var stream = request.File.OpenReadStream();
        var dto = await sender.Send(
            new AddTemplateVersionCommand
            {
                TemplateId = id,
                FileName = request.File.FileName,
                FileContent = stream,
                VariableSchemaJson = request.VariableSchemaJson,
                ExpectedVersion = expectedVersion,
            },
            ct);

        return Created(
            new Uri($"/api/v1/templates/{id}/versions", UriKind.Relative),
            new ApiResponse<TemplateVersionDto>(dto));
    }

    /// <summary>Audits template variables against the schema and publishes a Draft version as the active version.</summary>
    [HttpPost("{id:guid}:publish", Name = "Authoring_PublishTemplateVersion")]
    [Authorize(Policy = AuthorizationPolicies.CanManageTemplates)]
    [ProducesResponseType<ApiResponse<TemplateDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Publish(
        Guid id,
        [FromIfMatch] long expectedVersion,
        [FromBody] PublishTemplateVersionRequest request,
        CancellationToken ct)
    {
        var dto = await sender.Send(
            new PublishTemplateVersionCommand(id, request.VersionNumber, expectedVersion),
            ct);

        return Ok(new ApiResponse<TemplateDto>(dto));
    }

    /// <summary>Rolls back the active published version pointer to a previously archived version.</summary>
    [HttpPost("{id:guid}:rollback", Name = "Authoring_RollbackTemplateVersion")]
    [Authorize(Policy = AuthorizationPolicies.CanManageTemplates)]
    [ProducesResponseType<ApiResponse<TemplateDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Rollback(
        Guid id,
        [FromIfMatch] long expectedVersion,
        [FromBody] RollbackTemplateVersionRequest request,
        CancellationToken ct)
    {
        var dto = await sender.Send(
            new RollbackTemplateVersionCommand(id, request.TargetVersionNumber, expectedVersion),
            ct);

        return Ok(new ApiResponse<TemplateDto>(dto));
    }

    /// <summary>Deactivates a template and archives any currently published version.</summary>
    [HttpPost("{id:guid}:deactivate", Name = "Authoring_DeactivateTemplate")]
    [Authorize(Policy = AuthorizationPolicies.CanManageTemplates)]
    [ProducesResponseType<ApiResponse<TemplateDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Deactivate(Guid id, CancellationToken ct)
    {
        var dto = await sender.Send(new DeactivateTemplateCommand(id), ct);
        return Ok(new ApiResponse<TemplateDto>(dto));
    }

    /// <summary>Validates a sample JSON variables payload against a template version's JSON Schema (Draft 2020-12).</summary>
    [HttpPost("{id:guid}/validate-payload", Name = "Authoring_ValidateTemplatePayload")]
    [Authorize(Policy = AuthorizationPolicies.CanGenerateDocuments)]
    [ProducesResponseType<ApiResponse<PayloadValidationResultDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ValidatePayload(
        Guid id,
        [FromBody] ValidateTemplatePayloadRequest request,
        CancellationToken ct)
    {
        var dto = await sender.Send(
            new ValidateTemplatePayloadCommand(id, request.VersionNumber, request.Payload.GetRawText()),
            ct);

        return Ok(new ApiResponse<PayloadValidationResultDto>(dto));
    }
}
