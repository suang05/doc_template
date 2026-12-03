using FluentValidation;
using SmkDoc.Application.Common.Models;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Application.Features.Rendering.EnqueueDocumentJob;

public sealed class EnqueueDocumentJobCommandValidator : AbstractValidator<EnqueueDocumentJobCommand>
{
    public EnqueueDocumentJobCommandValidator()
    {
        RuleFor(x => x.TemplateSlug).NotEmpty().MaximumLength(100);
        RuleFor(x => x.OutputFormat).NotEmpty().MaximumLength(20);
        RuleFor(x => x.IdempotencyKey).NotEmpty().MaximumLength(128);
        RuleFor(x => x.PayloadFingerprint).NotEmpty().Length(64);
        RuleFor(x => x.Items).NotEmpty().Must(items => items.Count <= DocumentJob.MaxItemsPerBatch)
            .WithMessage($"Batch job cannot exceed {DocumentJob.MaxItemsPerBatch} items.");
        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(i => i.DocumentRef).NotEmpty().MaximumLength(150);
            item.RuleFor(i => i.VariablesJson)
                .Must(JsonObjectValidation.IsValidJsonObject)
                .WithMessage("Item variables must be a valid JSON object.");
        });
    }
}
