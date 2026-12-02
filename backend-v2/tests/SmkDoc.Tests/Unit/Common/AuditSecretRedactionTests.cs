using SmkDoc.Infrastructure.Persistence.Interceptors;
using Xunit;

namespace SmkDoc.Tests.Unit.Common;

public sealed class AuditSecretRedactionTests
{
    [Theory]
    [InlineData("PasswordHash")]
    [InlineData("EncryptedConnectionString")]
    [InlineData("SecretHmacHash")]
    [InlineData("ApiKeyPrefix")]
    [InlineData("RefreshTokenHash")]
    [InlineData("ApiKeyPepper")]
    public void IsSecretProperty_SensitivePropertyNames_ReturnsTrue(string propertyName)
    {
        Assert.True(AuditSaveChangesInterceptor.IsSecretProperty(propertyName));
    }

    [Theory]
    [InlineData("Name")]
    [InlineData("Slug")]
    [InlineData("Status")]
    [InlineData("PublishedVersionNumber")]
    public void IsSecretProperty_NonSensitivePropertyNames_ReturnsFalse(string propertyName)
    {
        Assert.False(AuditSaveChangesInterceptor.IsSecretProperty(propertyName));
    }
}
