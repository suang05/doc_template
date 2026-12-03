using FluentValidation;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.CreateTemplate;

public sealed class CreateTemplateCommandValidator : AbstractValidator<CreateTemplateCommand>
{
    public CreateTemplateCommandValidator()
    {
        RuleFor(x => x.Slug).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Category).MaximumLength(100).When(x => !string.IsNullOrEmpty(x.Category));
        RuleFor(x => x.FileName).NotEmpty().MaximumLength(255);
        RuleFor(x => x.FileContent).NotNull();
        When(x => x.RenderProfile is not null, () => RuleFor(x => x.RenderProfile!).SetValidator(new RenderProfileDtoValidator()));
        When(x => x.DatasetBindings is not null, () => RuleForEach(x => x.DatasetBindings!).SetValidator(new DatasetBindingDtoValidator()));
    }
}
