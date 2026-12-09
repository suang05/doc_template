using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Identity.Abstractions;

namespace SmkDoc.Application.Features.Identity.DeactivateManagementUser;

[ControlPlaneRequest]
public sealed record DeactivateManagementUserCommand(Guid UserId, Guid ActorUserId) : IRequest<UserSummaryDto>;
