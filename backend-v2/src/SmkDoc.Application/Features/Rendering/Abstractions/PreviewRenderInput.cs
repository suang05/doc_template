using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed record PreviewRenderInput
{
    public required Guid TenantId { get; init; }

    public PublishedTemplateManifest? Manifest { get; init; }

    public string? InlineTemplateContent { get; init; }

    public string? InlineTemplateFormat { get; init; }

    public required ReadOnlyMemory<byte> VariablesUtf8 { get; init; }

    public ReadOnlyMemory<byte>? DatasetParamsUtf8 { get; init; }

    public required OutputFormat OutputFormat { get; init; }

    public RenderProfileOverrideDto? RenderProfileOverride { get; init; }
}
