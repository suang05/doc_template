using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Identity.Abstractions;

namespace SmkDoc.Application.Features.Identity.Logout;

public sealed class LogoutCommandHandler(
    ITokenIssuer tokenIssuer,
    IRefreshTokenStore refreshTokenStore,
    TimeProvider timeProvider) : IRequestHandler<LogoutCommand, Unit>
{
    public async Task<Unit> Handle(LogoutCommand request, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            var hash = tokenIssuer.HashRefreshToken(request.RefreshToken);
            var existing = await refreshTokenStore.FindByTokenHashAsync(hash, cancellationToken);
            if (existing is not null)
            {
                await refreshTokenStore.RevokeFamilyAsync(existing.FamilyId, timeProvider.GetUtcNow(), cancellationToken);
            }
        }

        return Unit.Value;
    }
}
