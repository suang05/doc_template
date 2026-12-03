namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed record RenderProfileOverrideDto
{
    public string? PageSize { get; init; }

    public string? Orientation { get; init; }

    public decimal? MarginTopMm { get; init; }

    public decimal? MarginRightMm { get; init; }

    public decimal? MarginBottomMm { get; init; }

    public decimal? MarginLeftMm { get; init; }

    public decimal? CustomWidthMm { get; init; }

    public decimal? CustomHeightMm { get; init; }

    public string? HeaderHtml { get; init; }

    public string? FooterHtml { get; init; }

    public string? DefaultLocale { get; init; }

    public string? DefaultTimeZone { get; init; }
}
