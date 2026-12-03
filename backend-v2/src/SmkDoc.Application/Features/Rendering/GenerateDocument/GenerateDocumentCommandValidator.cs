using FluentValidation;

namespace SmkDoc.Application.Features.Rendering.GenerateDocument;

public sealed class GenerateDocumentCommandValidator : AbstractValidator<GenerateDocumentCommand>
{
    public GenerateDocumentCommandValidator()
    {
        RuleFor(x => x.TemplateSlug).NotEmpty().MaximumLength(100);
        RuleFor(x => x.DocumentRef).NotEmpty().MaximumLength(150);
        RuleFor(x => x.OutputFormat).NotEmpty().MaximumLength(20);
        RuleFor(x => x.IdempotencyKey).NotEmpty().MaximumLength(128);
        RuleFor(x => x.PayloadFingerprint).NotEmpty().Length(64);
        RuleFor(x => x.TemplateVersionNumber).GreaterThan(0).When(x => x.TemplateVersionNumber.HasValue);
    }
}
