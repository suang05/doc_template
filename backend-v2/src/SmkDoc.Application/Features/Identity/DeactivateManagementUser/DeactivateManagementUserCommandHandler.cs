using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Identity.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Identity;

namespace SmkDoc.Application.Features.Identity.DeactivateManagementUser;

public sealed class DeactivateManagementUserCommandHandler(
    IUserRepository userRepository,
    IUserStatusReader userStatusReader,
    IRefreshTokenStore refreshTokenStore,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<DeactivateManagementUserCommand, UserSummaryDto>
{
    public async Task<UserSummaryDto> Handle(DeactivateManagementUserCommand request, CancellationToken cancellationToken)
    {
        if (request.UserId == request.ActorUserId)
        {
            throw new ConflictException("Administrators cannot deactivate their own account.");
        }

        var user = await userRepository.FindByIdAsync((UserId)request.UserId, cancellationToken)
            ?? throw NotFoundException.For<User>(request.UserId);

        var now = timeProvider.GetUtcNow();
        user.Deactivate(now);
        await unitOfWork.CommitAsync(cancellationToken);
        await refreshTokenStore.RevokeAllForUserAsync(request.UserId, now, cancellationToken);
        await userStatusReader.InvalidateAsync(request.UserId, cancellationToken);

        return new UserSummaryDto
        {
            Id = user.Id.Value,
            Email = user.Email.Value,
            DisplayName = user.DisplayName,
            SystemRole = user.SystemRole.ToString(),
            IsActive = user.IsActive,
            Version = user.Version,
            CreatedAt = user.CreatedAt,
        };
    }
}
