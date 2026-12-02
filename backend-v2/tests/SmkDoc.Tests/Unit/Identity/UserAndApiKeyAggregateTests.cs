using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Identity;
using SmkDoc.Domain.Identity.Events;
using Xunit;

namespace SmkDoc.Tests.Unit.Identity;

public sealed class UserAndApiKeyAggregateTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void EmailAddress_Should_Normalize_Lowercase_And_Reject_Invalid()
    {
        var email = EmailAddress.Create("  Admin@Acme.Example ");
        Assert.Equal("admin@acme.example", email.Value);

        Assert.Throws<DomainValidationException>(() => EmailAddress.Create("not-an-email"));
        Assert.Throws<DomainValidationException>(() => EmailAddress.Create(""));
    }

    [Fact]
    public void User_AssignToTenant_And_RemoveFromTenant_Should_Update_Role_And_Enforce_Presence()
    {
        var user = User.Create(EmailAddress.Create("alice@acme.example"), "$2a$12$hash", "Alice", SystemRole.User, Now);
        var tenantId = TenantId.New();

        user.AssignToTenant(tenantId, TenantRole.Admin, Now);
        var membership = Assert.Single(user.Memberships);
        Assert.Equal(tenantId, membership.TenantId);
        Assert.Equal(TenantRole.Admin, membership.TenantRole);

        user.AssignToTenant(tenantId, TenantRole.Author, Now.AddSeconds(30));
        Assert.Equal(TenantRole.Author, Assert.Single(user.Memberships).TenantRole);

        user.RemoveFromTenant(tenantId, Now.AddMinutes(1));
        Assert.Empty(user.Memberships);

        Assert.Throws<NotFoundException>(() => user.RemoveFromTenant(tenantId, Now.AddMinutes(2)));
    }

    [Fact]
    public void ApiKey_Create_And_Revoke_Should_Validate_Hash_And_Emit_Revoked_Event()
    {
        var tenantId = TenantId.New();
        var validHash = new string('a', 64);

        Assert.Throws<DomainValidationException>(() =>
            ApiKey.Create(
                new ApiKeyCreationInput
                {
                    TenantId = tenantId,
                    Name = "Bad",
                    KeyPrefix = "short",
                    SecretHmacHash = validHash,
                    Scope = ApiKeyScope.ReadWrite,
                },
                Now));

        Assert.Throws<DomainValidationException>(() =>
            ApiKey.Create(
                new ApiKeyCreationInput
                {
                    TenantId = tenantId,
                    Name = "Bad",
                    KeyPrefix = "AbCdEf123456",
                    SecretHmacHash = "not-64-hex",
                    Scope = ApiKeyScope.ReadWrite,
                },
                Now));

        var apiKey = ApiKey.Create(
            new ApiKeyCreationInput
            {
                TenantId = tenantId,
                Name = "ERP Integration",
                KeyPrefix = "AbCdEf123456",
                SecretHmacHash = validHash,
                Scope = ApiKeyScope.ReadWrite,
                ExpiresAt = Now.AddDays(30),
            },
            Now);

        Assert.Null(apiKey.RevokedAt);
        Assert.Equal(1L, apiKey.Version);

        apiKey.Revoke(Now.AddHours(1));
        Assert.NotNull(apiKey.RevokedAt);
        Assert.Equal(2L, apiKey.Version);

        var ev = Assert.IsType<ApiKeyRevokedDomainEvent>(Assert.Single(apiKey.DomainEvents));
        Assert.Equal(apiKey.Id, ev.ApiKeyId);
        Assert.Equal("AbCdEf123456", ev.KeyPrefix);

        Assert.Throws<BusinessRuleViolationException>(() => apiKey.Revoke(Now.AddHours(2)));
    }
}
