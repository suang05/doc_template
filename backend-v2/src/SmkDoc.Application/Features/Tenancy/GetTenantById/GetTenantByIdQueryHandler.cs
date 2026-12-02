using MediatR;
using SmkDoc.Application.Features.Tenancy.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Tenancy;

namespace SmkDoc.Application.Features.Tenancy.GetTenantById;

public sealed class GetTenantByIdQueryHandler(ITenantReadModel readModel)
    : IRequestHandler<GetTenantByIdQuery, TenantDto>
{
    public async Task<TenantDto> Handle(GetTenantByIdQuery request, CancellationToken cancellationToken) =>
        await readModel.GetByIdAsync(request.TenantId, cancellationToken)
        ?? throw NotFoundException.For<Tenant>(request.TenantId);
}
