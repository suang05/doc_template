using FluentValidation;

namespace SmkDoc.Application.Features.Authoring.ValidateTemplatePayload;

public sealed class ValidateTemplatePayloadCommandValidator : AbstractValidator<ValidateTemplatePayloadCommand>
{
    public ValidateTemplatePayloadCommandValidator()
    {
        RuleFor(x => x.TemplateId).NotEmpty();
        RuleFor(x => x.PayloadJson).NotEmpty();
    }
}
