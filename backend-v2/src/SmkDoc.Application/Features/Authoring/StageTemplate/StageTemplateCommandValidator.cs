using FluentValidation;

namespace SmkDoc.Application.Features.Authoring.StageTemplate;

public sealed class StageTemplateCommandValidator : AbstractValidator<StageTemplateCommand>
{
    public StageTemplateCommandValidator()
    {
        RuleFor(x => x.FileName).NotEmpty().MaximumLength(255);
        RuleFor(x => x.FileContent).NotNull();
    }
}
