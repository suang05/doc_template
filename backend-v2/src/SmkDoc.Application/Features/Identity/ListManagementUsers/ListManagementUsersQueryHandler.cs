using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Identity.Abstractions;

namespace SmkDoc.Application.Features.Identity.ListManagementUsers;

public sealed class ListManagementUsersQueryHandler(IIdentityReadModel readModel)
    : IRequestHandler<ListManagementUsersQuery, PagedResult<UserSummaryDto>>
{
    public Task<PagedResult<UserSummaryDto>> Handle(
        ListManagementUsersQuery request,
        CancellationToken cancellationToken) =>
        readModel.ListManagementUsersAsync(request.Page, request.PageSize, request.Search, cancellationToken);
}
