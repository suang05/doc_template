using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed record RenderEngineInput
{
    public required Stream TemplateStream { get; init; }

    public required BoundDataContext BoundData { get; init; }

    public required RenderProfileDto EffectiveProfile { get; init; }

    public required OutputFormat OutputFormat { get; init; }

    public required IReadOnlyList<TenantFontAsset> TenantFonts { get; init; }
}
