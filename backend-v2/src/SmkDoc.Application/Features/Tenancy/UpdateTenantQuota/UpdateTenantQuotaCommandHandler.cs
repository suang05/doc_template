using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Tenancy.Abstractions;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Tenancy;

namespace SmkDoc.Application.Features.Tenancy.UpdateTenantQuota;

public sealed class UpdateTenantQuotaCommandHandler(
    ITenantRepository tenantRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<UpdateTenantQuotaCommand, TenantDto>
{
    public async Task<TenantDto> Handle(UpdateTenantQuotaCommand request, CancellationToken cancellationToken)
    {
        var tenant = await tenantRepository.FindByIdAsync((TenantId)request.TenantId, cancellationToken)
            ?? throw NotFoundException.For<Tenant>(request.TenantId);

        tenant.UpdateQuota(
            new TenantQuota
            {
                MaxTemplatesPerTenant = request.Quota.MaxTemplatesPerTenant,
                MaxDocumentsPerMonth = request.Quota.MaxDocumentsPerMonth,
                MaxBatchItems = request.Quota.MaxBatchItems,
                MaxStorageMb = request.Quota.MaxStorageMb,
                RetentionDays = request.Quota.RetentionDays,
            },
            timeProvider.GetUtcNow());

        await unitOfWork.CommitAsync(cancellationToken);
        return tenant.ToDto();
    }
}
