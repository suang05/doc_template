using FluentValidation;

namespace SmkDoc.Application.Features.Authoring.RollbackTemplateVersion;

public sealed class RollbackTemplateVersionCommandValidator : AbstractValidator<RollbackTemplateVersionCommand>
{
    public RollbackTemplateVersionCommandValidator()
    {
        RuleFor(x => x.TemplateId).NotEmpty();
        RuleFor(x => x.TargetVersionNumber).GreaterThan(0);
        RuleFor(x => x.ExpectedVersion).GreaterThan(0);
    }
}
