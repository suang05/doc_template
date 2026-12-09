using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Identity.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Identity;

namespace SmkDoc.Application.Features.Identity.RevokeApiKey;

public sealed class RevokeApiKeyCommandHandler(
    IApiKeyRepository apiKeyRepository,
    IApiKeyAuthenticator apiKeyAuthenticator,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<RevokeApiKeyCommand, Unit>
{
    public async Task<Unit> Handle(RevokeApiKeyCommand request, CancellationToken cancellationToken)
    {
        var apiKey = await apiKeyRepository.FindByIdAsync((ApiKeyId)request.ApiKeyId, cancellationToken)
            ?? throw NotFoundException.For<ApiKey>(request.ApiKeyId);

        apiKey.Revoke(timeProvider.GetUtcNow());
        await unitOfWork.CommitAsync(cancellationToken);
        await apiKeyAuthenticator.InvalidatePrefixAsync(apiKey.KeyPrefix, CancellationToken.None);
        return Unit.Value;
    }
}
