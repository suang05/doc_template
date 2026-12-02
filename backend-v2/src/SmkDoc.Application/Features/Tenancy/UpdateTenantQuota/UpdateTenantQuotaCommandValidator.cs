using FluentValidation;
using SmkDoc.Application.Features.Tenancy.Abstractions;

namespace SmkDoc.Application.Features.Tenancy.UpdateTenantQuota;

public sealed class UpdateTenantQuotaCommandValidator : AbstractValidator<UpdateTenantQuotaCommand>
{
    public UpdateTenantQuotaCommandValidator()
    {
        RuleFor(x => x.TenantId).NotEmpty();
        RuleFor(x => x.Quota).NotNull().SetValidator(new TenantQuotaDtoValidator());
    }
}
