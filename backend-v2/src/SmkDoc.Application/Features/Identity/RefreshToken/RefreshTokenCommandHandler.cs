using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Identity.Abstractions;
using SmkDoc.Domain.Identity;

namespace SmkDoc.Application.Features.Identity.RefreshToken;

public sealed class RefreshTokenCommandHandler(
    IUserRepository userRepository,
    ITokenIssuer tokenIssuer,
    IRefreshTokenStore refreshTokenStore,
    TimeProvider timeProvider) : IRequestHandler<RefreshTokenCommand, AuthTokensDto>
{
    public async Task<AuthTokensDto> Handle(RefreshTokenCommand request, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var hash = tokenIssuer.HashRefreshToken(request.RefreshToken);
        var existing = await refreshTokenStore.FindByTokenHashAsync(hash, cancellationToken)
            ?? throw new UnauthorizedAccessException("Refresh token is invalid.");

        if (existing.RevokedAt is not null)
        {
            await refreshTokenStore.RevokeFamilyAsync(existing.FamilyId, now, cancellationToken);
            throw new UnauthorizedAccessException("Refresh token reuse detected; session family revoked.");
        }

        if (existing.ExpiresAt <= now)
        {
            throw new UnauthorizedAccessException("Refresh token has expired.");
        }

        var user = await userRepository.FindByIdAsync((UserId)existing.UserId, cancellationToken);
        if (user is null || !user.IsActive)
        {
            await refreshTokenStore.RevokeFamilyAsync(existing.FamilyId, now, cancellationToken);
            throw new UnauthorizedAccessException("User account is inactive.");
        }

        var nextRefresh = tokenIssuer.GenerateRefreshToken();
        var newTokenId = await refreshTokenStore.CreateAsync(
            user.Id.Value, existing.FamilyId, nextRefresh.TokenHashHex, nextRefresh.ExpiresAt, cancellationToken);
        var replaced = await refreshTokenStore.MarkReplacedAsync(existing.Id, newTokenId, now, cancellationToken);
        if (!replaced)
        {
            await refreshTokenStore.RevokeFamilyAsync(existing.FamilyId, now, cancellationToken);
            throw new UnauthorizedAccessException("Refresh token reuse detected; session family revoked.");
        }

        var subject = new UserTokenSubject(user.Id.Value, user.Email.Value, user.DisplayName, user.SystemRole.ToString());
        var access = tokenIssuer.IssueAccessToken(subject);

        return new AuthTokensDto
        {
            AccessToken = access.AccessToken,
            RefreshToken = nextRefresh.RawToken,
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
