using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Identity.Abstractions;
using SmkDoc.Domain.Identity;

namespace SmkDoc.Application.Features.Identity.Login;

public sealed class LoginCommandHandler(
    IUserRepository userRepository,
    IPasswordHasher passwordHasher,
    ITokenIssuer tokenIssuer,
    IRefreshTokenStore refreshTokenStore) : IRequestHandler<LoginCommand, AuthTokensDto>
{
    public async Task<AuthTokensDto> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        var email = EmailAddress.Create(request.Email);
        var user = await userRepository.FindByEmailAsync(email, cancellationToken);
        if (user is null || !user.IsActive || !passwordHasher.Verify(request.Password, user.PasswordHash))
        {
            throw new UnauthorizedAccessException("Invalid email or password.");
        }

        var subject = new UserTokenSubject(user.Id.Value, user.Email.Value, user.DisplayName, user.SystemRole.ToString());
        var access = tokenIssuer.IssueAccessToken(subject);
        var refresh = tokenIssuer.GenerateRefreshToken();
        var familyId = Guid.CreateVersion7();

        await refreshTokenStore.CreateAsync(user.Id.Value, familyId, refresh.TokenHashHex, refresh.ExpiresAt, cancellationToken);

        return new AuthTokensDto
        {
            AccessToken = access.AccessToken,
            RefreshToken = refresh.RawToken,
            ExpiresInSeconds = access.ExpiresInSeconds,
            User = new CurrentUserDto
            {
                Id = user.Id.Value,
                Email = user.Email.Value,
                DisplayName = user.DisplayName,
                SystemRole = user.SystemRole.ToString(),
                IsActive = user.IsActive,
            },
        };
    }
}
