using MediatR;
using SmkDoc.Application.Features.Identity.Abstractions;

namespace SmkDoc.Application.Features.Identity.GetTenantUserById;

public sealed record GetTenantUserByIdQuery(Guid UserId) : IRequest<TenantMemberDto>;
