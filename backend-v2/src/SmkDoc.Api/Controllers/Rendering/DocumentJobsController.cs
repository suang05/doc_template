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
using SmkDoc.Application.Features.Rendering.CancelDocumentJob;
using SmkDoc.Application.Features.Rendering.DownloadDocumentJobArchive;
using SmkDoc.Application.Features.Rendering.EnqueueDocumentJob;
using SmkDoc.Application.Features.Rendering.GetDocumentJobById;
using SmkDoc.Application.Features.Rendering.ListDocumentJobs;
using SmkDoc.Application.Features.Rendering.RetryDocumentJob;

namespace SmkDoc.Api.Controllers.Rendering;

[ApiController]
[Route("api/v1/document-jobs")]
[Authorize(Policy = AuthorizationPolicies.CanGenerateDocuments)]
public sealed class DocumentJobsController(ISender sender) : ControllerBase
{
    private const long MaxJsonBodyBytes = 5L * 1024 * 1024;
    private static readonly JsonSerializerOptions FingerprintJsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>Lists asynchronous batch document jobs for the active tenant using cursor pagination.</summary>
    [HttpGet(Name = "Rendering_ListDocumentJobs")]
    [ProducesResponseType<CursorPagedApiResponse<DocumentJobSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] ListDocumentJobsRequest request, CancellationToken ct)
    {
        var result = await sender.Send(new ListDocumentJobsQuery(request.Cursor, request.Limit, request.Status), ct);
        return Ok(CursorPagedApiResponse<DocumentJobSummaryDto>.From(result));
    }

    /// <summary>Enqueues an asynchronous batch rendering job (1..500 items, Pipeline C, Idempotency-Key required).</summary>
    [HttpPost(Name = "Rendering_EnqueueDocumentJob")]
    [RateLimitPolicy("rendering-batch", permitLimit: 20, windowSeconds: 60)]
    [RequestSizeLimit(MaxJsonBodyBytes)]
    [ProducesResponseType<ApiResponse<DocumentJobStatusDto>>(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> Enqueue(
        [FromIdempotencyKey] string idempotencyKey,
        [FromBody] EnqueueDocumentJobRequest request,
        CancellationToken ct)
    {
        var fingerprint = PayloadFingerprintHasher.Compute("POST:/api/v1/document-jobs", JsonSerializer.SerializeToUtf8Bytes(request, FingerprintJsonOptions));
        var dto = await sender.Send(
            new EnqueueDocumentJobCommand
            {
                TemplateSlug = request.TemplateSlug,
                TemplateVersionNumber = request.TemplateVersionNumber,
                OutputFormat = request.OutputFormat,
                BundleAsZip = request.BundleAsZip ?? true,
                Items = [.. request.Items.Select(i => new EnqueueDocumentJobItemInput(
                    i.DocumentRef,
                    i.Variables is { } el ? el.GetRawText() : "{}"))],
                IdempotencyKey = idempotencyKey,
                PayloadFingerprint = fingerprint,
            },
            ct);

        Response.Headers.RetryAfter = "2";
        return Accepted(new Uri($"/api/v1/document-jobs/{dto.Id:D}", UriKind.Relative), new ApiResponse<DocumentJobStatusDto>(dto));
    }

    /// <summary>Retrieves full status and per-item outcomes for a batch document job.</summary>
    [HttpGet("{id:guid}", Name = "Rendering_GetDocumentJobById")]
    [ProducesResponseType<ApiResponse<DocumentJobDetailDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct) =>
        Ok(new ApiResponse<DocumentJobDetailDto>(await sender.Send(new GetDocumentJobByIdQuery(id), ct)));

    /// <summary>Cancels a queued batch job immediately or signals cancellation to a running worker.</summary>
    [HttpPost("{id:guid}:cancel", Name = "Rendering_CancelDocumentJob")]
    [ProducesResponseType<ApiResponse<DocumentJobStatusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken ct) =>
        Ok(new ApiResponse<DocumentJobStatusDto>(await sender.Send(new CancelDocumentJobCommand(id), ct)));

    /// <summary>Re-queues strictly the failed items of a Failed or PartiallySucceeded batch job.</summary>
    [HttpPost("{id:guid}:retry", Name = "Rendering_RetryDocumentJob")]
    [ProducesResponseType<ApiResponse<DocumentJobStatusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Retry(Guid id, CancellationToken ct) =>
        Ok(new ApiResponse<DocumentJobStatusDto>(await sender.Send(new RetryDocumentJobCommand(id), ct)));

    /// <summary>Streams the completed ZIP archive containing rendered documents and manifest.json.</summary>
    [HttpGet("{id:guid}/archive", Name = "Rendering_DownloadDocumentJobArchive")]
    [ProducesResponseType(typeof(FileStreamResult), StatusCodes.Status200OK, "application/zip", "application/octet-stream")]
    public async Task<IActionResult> DownloadArchive(Guid id, CancellationToken ct)
    {
        var binary = await sender.Send(new DownloadDocumentJobArchiveQuery(id), ct);
        BinaryDownloadHeaders.Apply(Response, binary, inline: false);
        return File(binary.Content, binary.ContentType);
    }
}
