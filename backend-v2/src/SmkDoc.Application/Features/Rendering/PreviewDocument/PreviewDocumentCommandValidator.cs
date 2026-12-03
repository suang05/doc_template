using FluentValidation;

namespace SmkDoc.Application.Features.Rendering.PreviewDocument;

public sealed class PreviewDocumentCommandValidator : AbstractValidator<PreviewDocumentCommand>
{
    public PreviewDocumentCommandValidator()
    {
        RuleFor(x => x.OutputFormat).NotEmpty().MaximumLength(20);
        RuleFor(x => x)
            .Must(x => !string.IsNullOrWhiteSpace(x.TemplateSlug) || !string.IsNullOrWhiteSpace(x.InlineTemplateContent))
            .WithMessage("Either templateSlug or inlineTemplateContent is required for preview.");
        RuleFor(x => x.TemplateVersionNumber).GreaterThan(0).When(x => x.TemplateVersionNumber.HasValue);
    }
}
