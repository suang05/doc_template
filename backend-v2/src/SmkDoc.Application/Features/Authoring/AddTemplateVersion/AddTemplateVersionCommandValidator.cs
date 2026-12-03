using FluentValidation;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.AddTemplateVersion;

public sealed class AddTemplateVersionCommandValidator : AbstractValidator<AddTemplateVersionCommand>
{
    public AddTemplateVersionCommandValidator()
    {
        RuleFor(x => x.TemplateId).NotEmpty();
        RuleFor(x => x.FileName).NotEmpty().MaximumLength(255);
        RuleFor(x => x.FileContent).NotNull();
        RuleFor(x => x.VariableSchemaJson)
            .Must(JsonObjectValidation.IsValidJsonObject)
            .WithMessage("VariableSchemaJson must be a valid JSON object.")
            .When(x => !string.IsNullOrWhiteSpace(x.VariableSchemaJson));
        When(x => x.RenderProfile is not null, () => RuleFor(x => x.RenderProfile!).SetValidator(new RenderProfileDtoValidator()));
        When(x => x.DatasetBindings is not null, () => RuleForEach(x => x.DatasetBindings!).SetValidator(new DatasetBindingDtoValidator()));
    }
}
