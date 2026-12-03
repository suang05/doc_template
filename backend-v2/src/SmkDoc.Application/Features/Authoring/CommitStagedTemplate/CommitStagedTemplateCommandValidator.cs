using FluentValidation;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.CommitStagedTemplate;

public sealed class CommitStagedTemplateCommandValidator : AbstractValidator<CommitStagedTemplateCommand>
{
    public CommitStagedTemplateCommandValidator()
    {
        RuleFor(x => x.StagedId).NotEmpty();
        When(x => x.TargetTemplateId is null, () =>
        {
            RuleFor(x => x.Slug).NotEmpty().MaximumLength(100);
            RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        });
        RuleFor(x => x.Category).MaximumLength(100).When(x => !string.IsNullOrEmpty(x.Category));
        RuleFor(x => x.VariableSchemaJson)
            .Must(JsonObjectValidation.IsValidJsonObject)
            .WithMessage("VariableSchemaJson must be a valid JSON object.")
            .When(x => !string.IsNullOrWhiteSpace(x.VariableSchemaJson));
        When(x => x.RenderProfile is not null, () => RuleFor(x => x.RenderProfile!).SetValidator(new RenderProfileDtoValidator()));
        When(x => x.DatasetBindings is not null, () => RuleForEach(x => x.DatasetBindings!).SetValidator(new DatasetBindingDtoValidator()));
    }
}
