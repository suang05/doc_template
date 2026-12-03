using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Rendering.Abstractions;

namespace SmkDoc.Application.Features.Rendering.EnqueueDocumentJob;

public sealed record EnqueueDocumentJobCommand : IRequest<DocumentJobStatusDto>, IIdempotentCommand
{
    public required string TemplateSlug { get; init; }

    public int? TemplateVersionNumber { get; init; }

    public required string OutputFormat { get; init; }

    public bool BundleAsZip { get; init; } = true;

    public required IReadOnlyList<EnqueueDocumentJobItemInput> Items { get; init; }

    public required string IdempotencyKey { get; init; }

    public required string PayloadFingerprint { get; init; }
}
