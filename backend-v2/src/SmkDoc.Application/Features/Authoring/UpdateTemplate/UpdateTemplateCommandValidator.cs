using FluentValidation;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.UpdateTemplate;

public sealed class UpdateTemplateCommandValidator : AbstractValidator<UpdateTemplateCommand>
{
    public UpdateTemplateCommandValidator()
    {
        RuleFor(x => x.TemplateId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Category).MaximumLength(100).When(x => !string.IsNullOrEmpty(x.Category));
        RuleFor(x => x.ExpectedVersion).GreaterThan(0);
        When(x => x.RenderProfile is not null, () => RuleFor(x => x.RenderProfile!).SetValidator(new RenderProfileDtoValidator()));
        When(x => x.DatasetBindings is not null, () => RuleForEach(x => x.DatasetBindings!).SetValidator(new DatasetBindingDtoValidator()));
    }
}
