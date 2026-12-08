using FluentValidation;
using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Features.Authoring.AddTemplateVersion;

public sealed class AddTemplateVersionCommandValidator : AbstractValidator<AddTemplateVersionCommand>
{
    public AddTemplateVersionCommandValidator()
    {
        RuleFor(x => x.TemplateId).NotEmpty();
        RuleFor(x => x.FileName).NotEmpty().MaximumLength(255);
        RuleFor(x => x.FileContent).NotNull();
        RuleFor(x => x.ExpectedVersion).GreaterThan(0);
        RuleFor(x => x.VariableSchemaJson)
            .Must(JsonObjectValidation.IsValidJsonObject)
            .WithMessage("VariableSchemaJson must be a valid JSON object.")
            .When(x => !string.IsNullOrWhiteSpace(x.VariableSchemaJson));
    }
}
