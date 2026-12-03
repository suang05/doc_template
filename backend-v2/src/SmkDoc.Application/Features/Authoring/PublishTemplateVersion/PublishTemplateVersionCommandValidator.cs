using FluentValidation;

namespace SmkDoc.Application.Features.Authoring.PublishTemplateVersion;

public sealed class PublishTemplateVersionCommandValidator : AbstractValidator<PublishTemplateVersionCommand>
{
    public PublishTemplateVersionCommandValidator()
    {
        RuleFor(x => x.TemplateId).NotEmpty();
        RuleFor(x => x.VersionNumber).GreaterThan(0);
        RuleFor(x => x.ExpectedVersion).GreaterThan(0);
    }
}
