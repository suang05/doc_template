using MediatR;

namespace SmkDoc.Application.Features.Identity.RemoveTenantUser;

public sealed record RemoveTenantUserCommand(Guid UserId) : IRequest<Unit>;
