using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Tenancy.Abstractions;

namespace SmkDoc.Application.Features.Tenancy.ListTenants;

public sealed class ListTenantsQueryHandler(ITenantReadModel readModel)
    : IRequestHandler<ListTenantsQuery, PagedResult<TenantSummaryDto>>
{
    public Task<PagedResult<TenantSummaryDto>> Handle(ListTenantsQuery request, CancellationToken cancellationToken) =>
        readModel.ListAsync(request.Page, request.PageSize, request.Search, request.Sort, cancellationToken);
}
