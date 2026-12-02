using MediatR;
using Microsoft.Extensions.Logging;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Identity.Abstractions;

namespace SmkDoc.Application.Features.Identity.Logout;

public sealed partial class LogoutCommandHandler(
    ITokenIssuer tokenIssuer,
    IRefreshTokenStore refreshTokenStore,
    TimeProvider timeProvider,
    ILogger<LogoutCommandHandler> logger) : IRequestHandler<LogoutCommand, Unit>
{
    public async Task<Unit> Handle(LogoutCommand request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return Unit.Value;
        }

        var hash = tokenIssuer.HashRefreshToken(request.RefreshToken);
        var existing = await refreshTokenStore.FindByTokenHashAsync(hash, cancellationToken);
        if (existing is null)
        {
            return Unit.Value;
        }

        if (existing.UserId != request.CurrentUserId)
        {
            LogCrossUserLogoutAttempt(logger, request.CurrentUserId, existing.UserId);
            return Unit.Value;
        }

        await refreshTokenStore.RevokeFamilyAsync(existing.FamilyId, timeProvider.GetUtcNow(), cancellationToken);
        return Unit.Value;
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "User {ActorUserId} attempted to revoke a refresh token belonging to {OwnerUserId}; ignored.")]
    private static partial void LogCrossUserLogoutAttempt(
        ILogger logger,
        Guid actorUserId,
        Guid ownerUserId);
}
