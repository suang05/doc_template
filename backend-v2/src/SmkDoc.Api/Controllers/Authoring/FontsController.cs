using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmkDoc.Api.Contracts.Authoring;
using SmkDoc.Api.Contracts.Common;
using SmkDoc.Api.Security;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Application.Features.Authoring.DeleteFont;
using SmkDoc.Application.Features.Authoring.GetFontById;
using SmkDoc.Application.Features.Authoring.ListFonts;
using SmkDoc.Application.Features.Authoring.UploadFont;

namespace SmkDoc.Api.Controllers.Authoring;

[ApiController]
[Route("api/v1/fonts")]
public sealed class FontsController(ISender sender) : ControllerBase
{
    private const long MaxFontMultipartBytes = 11L * 1024 * 1024;

    /// <summary>Lists custom fonts registered for the active tenant.</summary>
    [HttpGet(Name = "Authoring_ListFonts")]
    [Authorize(Policy = AuthorizationPolicies.CanGenerateDocuments)]
    [ProducesResponseType<PagedApiResponse<FontDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new ListFontsQuery(page, pageSize, search), ct);
        return Ok(PagedApiResponse<FontDto>.From(result));
    }

    /// <summary>Uploads and registers a custom TTF, OTF, or WOFF2 font for the active tenant.</summary>
    [HttpPost(Name = "Authoring_UploadFont")]
    [Authorize(Policy = AuthorizationPolicies.CanManageTemplates)]
    [RateLimitPolicy("authoring-upload", permitLimit: 30, windowSeconds: 60)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxFontMultipartBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxFontMultipartBytes)]
    [ProducesResponseType<ApiResponse<FontDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Upload([FromForm] UploadFontRequest request, CancellationToken ct)
    {
        await using var stream = request.File.OpenReadStream();
        var dto = await sender.Send(
            new UploadFontCommand
            {
                Slug = request.Slug,
                FamilyName = request.FamilyName,
                Weight = request.Weight,
                Style = request.Style,
                FileName = request.File.FileName,
                FileContent = stream,
            },
            ct);

        return Created(new Uri($"/api/v1/fonts/{dto.Id}", UriKind.Relative), new ApiResponse<FontDto>(dto));
    }

    /// <summary>Retrieves metadata for a single registered tenant font.</summary>
    [HttpGet("{id:guid}", Name = "Authoring_GetFontById")]
    [Authorize(Policy = AuthorizationPolicies.CanGenerateDocuments)]
    [ProducesResponseType<ApiResponse<FontDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        var dto = await sender.Send(new GetFontByIdQuery(id), ct);
        return Ok(new ApiResponse<FontDto>(dto));
    }

    /// <summary>Deletes a registered tenant font and removes its file from object storage.</summary>
    [HttpDelete("{id:guid}", Name = "Authoring_DeleteFont")]
    [Authorize(Policy = AuthorizationPolicies.CanManageTemplates)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await sender.Send(new DeleteFontCommand(id), ct);
        return NoContent();
    }
}
