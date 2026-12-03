using System.Diagnostics.CodeAnalysis;

namespace SmkDoc.Application.Features.Authoring.Abstractions;

[ExcludeFromCodeCoverage]
public sealed record RenderProfileDto
{
    public string PageSize { get; init; } = "A4";

    public string Orientation { get; init; } = "Portrait";

    public decimal MarginTopMm { get; init; } = 15m;

    public decimal MarginRightMm { get; init; } = 15m;

    public decimal MarginBottomMm { get; init; } = 15m;

    public decimal MarginLeftMm { get; init; } = 15m;

    public decimal? CustomWidthMm { get; init; }

    public decimal? CustomHeightMm { get; init; }

    public string? HeaderHtml { get; init; }

    public string? FooterHtml { get; init; }

    public string DefaultLocale { get; init; } = "th-TH";

    public string DefaultTimeZone { get; init; } = "Asia/Bangkok";
}
