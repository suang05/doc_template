using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Tenancy.Abstractions;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Tenancy;

namespace SmkDoc.Application.Features.Tenancy.ActivateTenant;

public sealed class ActivateTenantCommandHandler(
    ITenantRepository tenantRepository,
    ITenantStatusReader tenantStatusReader,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<ActivateTenantCommand, TenantDto>
{
    public async Task<TenantDto> Handle(ActivateTenantCommand request, CancellationToken cancellationToken)
    {
        var tenant = await tenantRepository.FindByIdAsync((TenantId)request.TenantId, cancellationToken)
            ?? throw NotFoundException.For<Tenant>(request.TenantId);

        tenant.Activate(timeProvider.GetUtcNow());
        await unitOfWork.CommitAsync(cancellationToken);
        await tenantStatusReader.InvalidateAsync(request.TenantId, CancellationToken.None);
        return tenant.ToDto();
    }
}
