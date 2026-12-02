using FluentValidation;

namespace SmkDoc.Application.Features.Tenancy.Abstractions;

public sealed class TenantQuotaDtoValidator : AbstractValidator<TenantQuotaDto>
{
    public TenantQuotaDtoValidator()
    {
        RuleFor(x => x.MaxTemplatesPerTenant).InclusiveBetween(1, 10_000);
        RuleFor(x => x.MaxDocumentsPerMonth).InclusiveBetween(1, 10_000_000);
        RuleFor(x => x.MaxBatchItems).InclusiveBetween(1, 500);
        RuleFor(x => x.MaxStorageMb).InclusiveBetween(100, 1_048_576);
        RuleFor(x => x.RetentionDays).InclusiveBetween(1, 3_650);
    }
}
