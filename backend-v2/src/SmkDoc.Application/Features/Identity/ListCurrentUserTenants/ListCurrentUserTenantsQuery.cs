using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Identity.Abstractions;

namespace SmkDoc.Application.Features.Identity.ListCurrentUserTenants;

[AllowAnonymousTenant]
public sealed record ListCurrentUserTenantsQuery(Guid UserId, bool IsSuperAdmin)
    : IRequest<IReadOnlyList<UserTenantMembershipDto>>;
