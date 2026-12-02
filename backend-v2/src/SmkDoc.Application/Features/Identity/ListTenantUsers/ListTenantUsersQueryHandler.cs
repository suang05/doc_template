using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Identity.Abstractions;

namespace SmkDoc.Application.Features.Identity.ListTenantUsers;

public sealed class ListTenantUsersQueryHandler(IIdentityReadModel readModel)
    : IRequestHandler<ListTenantUsersQuery, PagedResult<TenantMemberDto>>
{
    public Task<PagedResult<TenantMemberDto>> Handle(
        ListTenantUsersQuery request,
        CancellationToken cancellationToken) =>
        readModel.ListTenantMembersAsync(request.Page, request.PageSize, request.Search, cancellationToken);
}
