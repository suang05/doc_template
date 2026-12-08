using System.Text;
using System.Text.Json;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmkDoc.Api.Binders;
using SmkDoc.Api.Contracts.Common;
using SmkDoc.Api.Contracts.Rendering;
using SmkDoc.Api.Filters;
using SmkDoc.Api.Security;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Application.Features.Rendering.DownloadDocument;
using SmkDoc.Application.Features.Rendering.GenerateDocument;
using SmkDoc.Application.Features.Rendering.GetDocumentById;
using SmkDoc.Application.Features.Rendering.ListDocumentVersions;
using SmkDoc.Application.Features.Rendering.PreviewDocument;

namespace SmkDoc.Api.Controllers.Rendering;

[ApiController]
[Route("api/v1/documents")]
[Authorize(Policy = AuthorizationPolicies.CanGenerateDocuments)]
public sealed class DocumentsController(ISender sender) : ControllerBase
{
    private const long MaxJsonBodyBytes = 5L * 1024 * 1024;
    private static readonly JsonSerializerOptions FingerprintJsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>Synchronously generates, persists, and audits a document artifact (Pipeline A, Idempotency-Key required).</summary>
    [HttpPost(Name = "Rendering_GenerateDocument")]
    [RateLimitPolicy("rendering-sync", permitLimit: 60, windowSeconds: 60)]
    [RequestSizeLimit(MaxJsonBodyBytes)]
    [ProducesResponseType<ApiResponse<GenerateDocumentDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Generate(
        [FromIdempotencyKey] string idempotencyKey,
        [FromBody] GenerateDocumentRequest request,
        CancellationToken ct)
    {
        var fingerprint = PayloadFingerprintHasher.Compute("POST:/api/v1/documents", JsonSerializer.SerializeToUtf8Bytes(request, FingerprintJsonOptions));
        var dto = await sender.Send(
            new GenerateDocumentCommand
            {
                TemplateSlug = request.TemplateSlug,
                TemplateVersionNumber = request.TemplateVersionNumber,
                DocumentRef = request.DocumentRef,
                OutputFormat = request.OutputFormat,
                VariablesUtf8 = ToUtf8Bytes(request.Variables),
                DatasetParamsUtf8 = request.DatasetParams is { } dp ? ToUtf8Bytes(dp) : null,
                AllowRevision = request.AllowRevision ?? false,
                RenderProfileOverride = request.RenderProfileOverride,
                IdempotencyKey = idempotencyKey,
                PayloadFingerprint = fingerprint,
            },
            ct);

        return Created(new Uri($"/api/v1/documents/{dto.Id:D}", UriKind.Relative), new ApiResponse<GenerateDocumentDto>(dto));
    }

    /// <summary>Renders an ephemeral stateless document preview with zero DB/MinIO/Log persistence (Pipeline B).</summary>
    [HttpPost("preview", Name = "Rendering_PreviewDocument")]
    [RateLimitPolicy("rendering-preview", permitLimit: 60, windowSeconds: 60)]
    [RequestSizeLimit(MaxJsonBodyBytes)]
    [ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK, "application/pdf", "application/octet-stream", "text/html", "text/csv")]
    public async Task<IActionResult> Preview([FromBody] PreviewDocumentRequest request, CancellationToken ct)
    {
        var binary = await sender.Send(
            new PreviewDocumentCommand
            {
                TemplateSlug = request.TemplateSlug,
                TemplateVersionNumber = request.TemplateVersionNumber,
                InlineTemplateContent = request.InlineTemplateContent,
                InlineTemplateFormat = request.InlineTemplateFormat,
                OutputFormat = request.OutputFormat,
                VariablesUtf8 = ToUtf8Bytes(request.Variables),
                DatasetParamsUtf8 = request.DatasetParams is { } dp ? ToUtf8Bytes(dp) : null,
                RenderProfileOverride = request.RenderProfileOverride,
            },
            ct);

        BinaryDownloadHeaders.Apply(Response, binary, inline: true);
        return File(binary.Content, binary.ContentType);
    }

    /// <summary>Retrieves metadata and version history for a generated document.</summary>
    [HttpGet("{id:guid}", Name = "Rendering_GetDocumentById")]
    [ProducesResponseType<ApiResponse<DocumentDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct) =>
        Ok(new ApiResponse<DocumentDto>(await sender.Send(new GetDocumentByIdQuery(id), ct)));

    /// <summary>Lists all immutable versions of a generated document ordered newest first.</summary>
    [HttpGet("{id:guid}/versions", Name = "Rendering_ListDocumentVersions")]
    [ProducesResponseType<ApiResponse<IReadOnlyList<DocumentVersionDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListVersions(Guid id, CancellationToken ct) =>
        Ok(new ApiResponse<IReadOnlyList<DocumentVersionDto>>(await sender.Send(new ListDocumentVersionsQuery(id), ct)));

    /// <summary>Streams the binary artifact for the latest or specified version of a document.</summary>
    [HttpGet("{id:guid}/download", Name = "Rendering_DownloadDocument")]
    [ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK, "application/octet-stream", "application/pdf", "text/html", "text/csv")]
    public async Task<IActionResult> Download(Guid id, [FromQuery] int? version = null, CancellationToken ct = default)
    {
        var binary = await sender.Send(new DownloadDocumentQuery(id, version), ct);
        BinaryDownloadHeaders.Apply(Response, binary, inline: false);
        return File(binary.Content, binary.ContentType);
    }

    private static ReadOnlyMemory<byte> ToUtf8Bytes(JsonElement? element) =>
        element is { } el ? Encoding.UTF8.GetBytes(el.GetRawText()) : "{}"u8.ToArray();
}
