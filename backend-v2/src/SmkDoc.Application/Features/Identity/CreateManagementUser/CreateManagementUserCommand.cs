using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Identity.Abstractions;

namespace SmkDoc.Application.Features.Identity.CreateManagementUser;

[ControlPlaneRequest]
public sealed record CreateManagementUserCommand : IRequest<UserSummaryDto>
{
    public required string Email { get; init; }

    public required string Password { get; init; }

    public required string DisplayName { get; init; }

    public required string SystemRole { get; init; }
}
