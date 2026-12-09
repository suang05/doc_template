using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Identity.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Identity;

namespace SmkDoc.Application.Features.Identity.ActivateManagementUser;

public sealed class ActivateManagementUserCommandHandler(
    IUserRepository userRepository,
    IUserStatusReader userStatusReader,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<ActivateManagementUserCommand, UserSummaryDto>
{
    public async Task<UserSummaryDto> Handle(ActivateManagementUserCommand request, CancellationToken cancellationToken)
    {
        var user = await userRepository.FindByIdAsync((UserId)request.UserId, cancellationToken)
            ?? throw NotFoundException.For<User>(request.UserId);

        user.Activate(timeProvider.GetUtcNow());
        await unitOfWork.CommitAsync(cancellationToken);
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
