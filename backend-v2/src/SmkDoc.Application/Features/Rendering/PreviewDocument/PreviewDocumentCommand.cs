using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Rendering.Abstractions;

namespace SmkDoc.Application.Features.Rendering.PreviewDocument;

public sealed record PreviewDocumentCommand : IRequest<BinaryStreamDto>
{
    public string? TemplateSlug { get; init; }

    public int? TemplateVersionNumber { get; init; }

    public string? InlineTemplateContent { get; init; }

    public string? InlineTemplateFormat { get; init; }

    public required string OutputFormat { get; init; }

    public required ReadOnlyMemory<byte> VariablesUtf8 { get; init; }

    public ReadOnlyMemory<byte>? DatasetParamsUtf8 { get; init; }

    public RenderProfileOverrideDto? RenderProfileOverride { get; init; }
}
