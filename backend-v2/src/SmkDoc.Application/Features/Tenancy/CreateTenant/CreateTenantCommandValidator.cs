using FluentValidation;
using SmkDoc.Application.Features.Tenancy.Abstractions;

namespace SmkDoc.Application.Features.Tenancy.CreateTenant;

public sealed class CreateTenantCommandValidator : AbstractValidator<CreateTenantCommand>
{
    public CreateTenantCommandValidator()
    {
        RuleFor(x => x.Slug).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        When(x => x.Quota is not null, () => RuleFor(x => x.Quota!).SetValidator(new TenantQuotaDtoValidator()));
    }
}
