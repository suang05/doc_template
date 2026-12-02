using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Identity.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Identity;

namespace SmkDoc.Application.Features.Identity.CreateManagementUser;

public sealed class CreateManagementUserCommandHandler(
    IUserRepository userRepository,
    IPasswordHasher passwordHasher,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<CreateManagementUserCommand, UserSummaryDto>
{
    public async Task<UserSummaryDto> Handle(CreateManagementUserCommand request, CancellationToken cancellationToken)
    {
        var email = EmailAddress.Create(request.Email);
        if (await userRepository.ExistsByEmailAsync(email, cancellationToken))
        {
            throw new ConflictException($"A user with email '{email.Value}' already exists.");
        }

        if (!Enum.TryParse<SystemRole>(request.SystemRole, ignoreCase: true, out var role) || role == SystemRole.None)
        {
            throw DomainValidationException.InvalidFormat(nameof(request.SystemRole), request.SystemRole);
        }

        var passwordHash = passwordHasher.Hash(request.Password);
        var user = User.Create(email, passwordHash, request.DisplayName, role, timeProvider.GetUtcNow());
        userRepository.Add(user);
        await unitOfWork.CommitAsync(cancellationToken);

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
