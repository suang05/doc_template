using FluentValidation;

namespace SmkDoc.Application.Features.Authoring.UploadFont;

public sealed class UploadFontCommandValidator : AbstractValidator<UploadFontCommand>
{
    public UploadFontCommandValidator()
    {
        RuleFor(x => x.Slug).NotEmpty().MaximumLength(120);
        RuleFor(x => x.FamilyName).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Weight).InclusiveBetween(100, 900).Must(w => w % 100 == 0)
            .WithMessage("Weight must be a multiple of 100 (100..900).");
        RuleFor(x => x.Style).Must(s =>
            string.Equals(s, "normal", StringComparison.OrdinalIgnoreCase)
            || string.Equals(s, "italic", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Style must be 'normal' or 'italic'.");
        RuleFor(x => x.FileName).NotEmpty().MaximumLength(255);
        RuleFor(x => x.FileContent).NotNull();
    }
}
