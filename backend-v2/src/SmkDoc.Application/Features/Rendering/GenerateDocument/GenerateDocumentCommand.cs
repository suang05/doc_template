using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Rendering.Abstractions;

namespace SmkDoc.Application.Features.Rendering.GenerateDocument;

public sealed record GenerateDocumentCommand : IRequest<GenerateDocumentDto>, IIdempotentCommand
{
    public required string TemplateSlug { get; init; }

    public int? TemplateVersionNumber { get; init; }

    public required string DocumentRef { get; init; }

    public required string OutputFormat { get; init; }

    public required ReadOnlyMemory<byte> VariablesUtf8 { get; init; }

    public ReadOnlyMemory<byte>? DatasetParamsUtf8 { get; init; }

    public bool AllowRevision { get; init; }

    public RenderProfileOverrideDto? RenderProfileOverride { get; init; }

    public required string IdempotencyKey { get; init; }

    public required string PayloadFingerprint { get; init; }
}
