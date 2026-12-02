using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Identity.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Identity;

namespace SmkDoc.Application.Features.Identity.CreateApiKey;

public sealed class CreateApiKeyCommandHandler(
    ITenantContext tenantContext,
    IApiKeyRepository apiKeyRepository,
    IApiKeyCrypto apiKeyCrypto,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<CreateApiKeyCommand, CreatedApiKeyDto>
{
    public async Task<CreatedApiKeyDto> Handle(CreateApiKeyCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        if (!Enum.TryParse<ApiKeyScope>(request.Scope, ignoreCase: true, out var scope) || scope == ApiKeyScope.None)
        {
            throw DomainValidationException.InvalidFormat(nameof(request.Scope), request.Scope);
        }

        var generated = apiKeyCrypto.Generate();
        var apiKey = ApiKey.Create(
            new ApiKeyCreationInput
            {
                TenantId = tenantId,
                Name = request.Name,
                KeyPrefix = generated.KeyPrefix,
                SecretHmacHash = generated.SecretHmacHash,
                Scope = scope,
                ExpiresAt = request.ExpiresAt,
            },
            timeProvider.GetUtcNow());

        apiKeyRepository.Add(apiKey);
        await unitOfWork.CommitAsync(cancellationToken);

        return new CreatedApiKeyDto
        {
            Id = apiKey.Id.Value,
            Name = apiKey.Name,
            KeyPrefix = apiKey.KeyPrefix,
            PlainTextKey = generated.PlainTextKey,
            Scope = apiKey.Scope.ToString(),
            ExpiresAt = apiKey.ExpiresAt,
            Version = apiKey.Version,
            CreatedAt = apiKey.CreatedAt,
        };
    }
}
