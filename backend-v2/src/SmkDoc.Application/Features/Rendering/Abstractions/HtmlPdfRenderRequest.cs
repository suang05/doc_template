using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed record HtmlPdfRenderRequest
{
    public required Stream HtmlStream { get; init; }

    public required RenderProfileDto Profile { get; init; }

    public required IReadOnlyList<TenantFontAsset> TenantFonts { get; init; }
}
