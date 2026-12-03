using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Domain.Authoring;

public sealed record RenderProfile
{
    private static readonly HashSet<string> AllowedPageSizes = new(StringComparer.Ordinal)
    {
        "A4",
        "A3",
        "Letter",
        "Legal",
        "CustomMm",
    };

    private static readonly HashSet<string> AllowedOrientations = new(StringComparer.Ordinal)
    {
        "Portrait",
        "Landscape",
    };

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

    public static RenderProfile Default() => new();

    public static RenderProfile Validate(RenderProfile input)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (!AllowedPageSizes.Contains(input.PageSize))
        {
            throw DomainValidationException.InvalidFormat(nameof(PageSize), input.PageSize);
        }

        if (!AllowedOrientations.Contains(input.Orientation))
        {
            throw DomainValidationException.InvalidFormat(nameof(Orientation), input.Orientation);
        }

        ValidateMargin(input.MarginTopMm, nameof(MarginTopMm));
        ValidateMargin(input.MarginRightMm, nameof(MarginRightMm));
        ValidateMargin(input.MarginBottomMm, nameof(MarginBottomMm));
        ValidateMargin(input.MarginLeftMm, nameof(MarginLeftMm));

        if (string.Equals(input.PageSize, "CustomMm", StringComparison.Ordinal)
            && (input.CustomWidthMm is null or <= 10m or > 2000m
                || input.CustomHeightMm is null or <= 10m or > 2000m))
        {
            throw DomainValidationException.InvalidFormat(nameof(CustomWidthMm), "CustomMm requires width and height between 10 and 2000 mm.");
        }

        return new RenderProfile
        {
            PageSize = input.PageSize,
            Orientation = input.Orientation,
            MarginTopMm = input.MarginTopMm,
            MarginRightMm = input.MarginRightMm,
            MarginBottomMm = input.MarginBottomMm,
            MarginLeftMm = input.MarginLeftMm,
            CustomWidthMm = input.CustomWidthMm,
            CustomHeightMm = input.CustomHeightMm,
            HeaderHtml = Guard.OptionalMaxLength(input.HeaderHtml, 20_000),
            FooterHtml = Guard.OptionalMaxLength(input.FooterHtml, 20_000),
            DefaultLocale = Guard.NotNullOrWhiteSpace(input.DefaultLocale, 20),
            DefaultTimeZone = Guard.NotNullOrWhiteSpace(input.DefaultTimeZone, 64),
        };
    }

    private static void ValidateMargin(decimal value, string fieldName)
    {
        if (value < 0m || value > 100m)
        {
            throw DomainValidationException.InvalidFormat(fieldName, "Margin must be between 0 and 100 mm.");
        }
    }
}
