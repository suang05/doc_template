using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Tenancy.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Tenancy;

namespace SmkDoc.Application.Features.Tenancy.CreateTenant;

public sealed class CreateTenantCommandHandler(
    ITenantRepository tenantRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<CreateTenantCommand, TenantDto>
{
    public async Task<TenantDto> Handle(CreateTenantCommand request, CancellationToken cancellationToken)
    {
        var slug = TenantSlug.Create(request.Slug);
        if (await tenantRepository.ExistsBySlugAsync(slug, cancellationToken))
        {
            throw ConflictException.DuplicateSlug(slug.Value);
        }

        var quota = request.Quota is null
            ? null
            : new TenantQuota
            {
                MaxTemplatesPerTenant = request.Quota.MaxTemplatesPerTenant,
                MaxDocumentsPerMonth = request.Quota.MaxDocumentsPerMonth,
                MaxBatchItems = request.Quota.MaxBatchItems,
                MaxStorageMb = request.Quota.MaxStorageMb,
                RetentionDays = request.Quota.RetentionDays,
            };

        var tenant = Tenant.Create(slug, request.Name, quota, timeProvider.GetUtcNow());
        tenantRepository.Add(tenant);
        await unitOfWork.CommitAsync(cancellationToken);
        return tenant.ToDto();
    }
}
