using FluentValidation;

namespace SmkDoc.Application.Features.Authoring.Abstractions;

public sealed class RenderProfileDtoValidator : AbstractValidator<RenderProfileDto>
{
    private static readonly HashSet<string> AllowedPageSizes = new(StringComparer.Ordinal)
    {
        "A4", "A3", "Letter", "Legal", "CustomMm",
    };

    private static readonly HashSet<string> AllowedOrientations = new(StringComparer.Ordinal)
    {
        "Portrait", "Landscape",
    };

    public RenderProfileDtoValidator()
    {
        RuleFor(x => x.PageSize).Must(s => AllowedPageSizes.Contains(s))
            .WithMessage("PageSize must be A4, A3, Letter, Legal, or CustomMm.");
        RuleFor(x => x.Orientation).Must(o => AllowedOrientations.Contains(o))
            .WithMessage("Orientation must be Portrait or Landscape.");
        RuleFor(x => x.MarginTopMm).InclusiveBetween(0m, 100m);
        RuleFor(x => x.MarginRightMm).InclusiveBetween(0m, 100m);
        RuleFor(x => x.MarginBottomMm).InclusiveBetween(0m, 100m);
        RuleFor(x => x.MarginLeftMm).InclusiveBetween(0m, 100m);
        RuleFor(x => x.DefaultLocale).NotEmpty().MaximumLength(20);
        RuleFor(x => x.DefaultTimeZone).NotEmpty().MaximumLength(64);
    }
}
