using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Identity.Events;

namespace SmkDoc.Domain.Identity;

public sealed class ApiKey : AggregateRoot<ApiKeyId>, IMustHaveTenant
{
    private ApiKey()
    {
    }

    public TenantId TenantId { get; private init; }

    public string Name { get; private set; } = string.Empty;

    public string KeyPrefix { get; private init; } = string.Empty;

    public string SecretHmacHash { get; private init; } = string.Empty;

    public ApiKeyScope Scope { get; private init; }

    public DateTimeOffset? ExpiresAt { get; private init; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public static ApiKey Create(ApiKeyCreationInput input, DateTimeOffset now)
    {
        if (input.Scope == ApiKeyScope.None)
        {
            throw DomainValidationException.Required(nameof(ApiKeyScope));
        }

        var prefix = Guard.NotNullOrWhiteSpace(input.KeyPrefix, 12);
        if (prefix.Length != 12)
        {
            throw DomainValidationException.InvalidFormat(nameof(KeyPrefix), prefix);
        }

        if (input.ExpiresAt is { } exp && exp <= now)
        {
            throw DomainValidationException.InvalidFormat(nameof(ExpiresAt), exp.ToString("O"));
        }

        var secretHash = Guard.NotNullOrWhiteSpace(input.SecretHmacHash, 64);
        if (secretHash.Length != 64)
        {
            throw DomainValidationException.InvalidFormat(nameof(SecretHmacHash), "Expected 64-character hex HMAC-SHA256 digest.");
        }

        var key = new ApiKey
        {
            Id = ApiKeyId.New(),
            TenantId = input.TenantId,
            Name = Guard.NotNullOrWhiteSpace(input.Name, 120),
            KeyPrefix = prefix,
            SecretHmacHash = secretHash,
            Scope = input.Scope,
            ExpiresAt = input.ExpiresAt,
        };
        key.InitializeRoot(now);
        return key;
    }

    public void Revoke(DateTimeOffset now)
    {
        if (RevokedAt is not null)
        {
            throw new BusinessRuleViolationException("API key is already revoked.", ErrorCodes.ResourceConflict);
        }

        RevokedAt = now;
        SetUpdated(now);
        AddDomainEvent(new ApiKeyRevokedDomainEvent(Guid.CreateVersion7(), Id, TenantId, KeyPrefix, now));
    }
}
