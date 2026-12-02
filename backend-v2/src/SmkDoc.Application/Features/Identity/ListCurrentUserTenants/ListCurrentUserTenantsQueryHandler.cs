using MediatR;
using SmkDoc.Application.Features.Identity.Abstractions;

namespace SmkDoc.Application.Features.Identity.ListCurrentUserTenants;

public sealed class ListCurrentUserTenantsQueryHandler(IUserMembershipReader membershipReader)
    : IRequestHandler<ListCurrentUserTenantsQuery, IReadOnlyList<UserTenantMembershipDto>>
{
    public Task<IReadOnlyList<UserTenantMembershipDto>> Handle(
        ListCurrentUserTenantsQuery request,
        CancellationToken cancellationToken) =>
        membershipReader.ListUserTenantsAsync(request.UserId, request.IsSuperAdmin, cancellationToken);
}
