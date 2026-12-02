using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SmkDoc.Infrastructure.Configuration;
using Xunit;

namespace SmkDoc.Tests.Unit.Configuration;

public sealed class PlatformOptionsValidationTests
{
    private static readonly string ValidAesKeyBase64 = Convert.ToBase64String(new byte[32]);

    [Fact]
    public void EncryptionOptionsValidator_WhenKeyIsValid32BytesAndMatchesActiveKeyId_Succeeds()
    {
        var options = new EncryptionOptions { ActiveKeyId = "v1" };
        options.KeyRing["v1"] = ValidAesKeyBase64;

        var result = new EncryptionOptionsValidator().Validate(null, options);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void EncryptionOptionsValidator_WhenKeyIsNot32BytesOrActiveMissing_Fails()
    {
        var options = new EncryptionOptions { ActiveKeyId = "v2" };
        options.KeyRing["v1"] = Convert.ToBase64String(new byte[16]);

        var result = new EncryptionOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        Assert.NotNull(result.Failures);
        Assert.Equal(2, result.Failures.Count());
    }

    [Fact]
    public void SmtpOptionsValidator_WhenDisabled_SucceedsWithoutCredentials()
    {
        var options = new SmtpOptions { Enabled = false };

        var result = new SmtpOptionsValidator().Validate(null, options);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void SmtpOptionsValidator_WhenEnabledAndIncomplete_Fails()
    {
        var options = new SmtpOptions { Enabled = true, Host = string.Empty, Port = 0 };

        var result = new SmtpOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
    }

    [Fact]
    public void AuthOptions_WhenSecretsAreShort_ThrowsOptionsValidationException()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Security:Auth:ApiKeyHmacPepper"] = "too-short",
                ["Security:Auth:JwtSigningKey"] = "too-short",
                ["Security:Auth:JwtIssuer"] = "SmkDoc",
                ["Security:Auth:JwtAudience"] = "SmkDoc.Portal",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config);
        services.AddPlatformOptions(validateOnStart: false);

        using var provider = services.BuildServiceProvider();
        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<AuthOptions>>().Value);
    }

    [Fact]
    public void WorkerOptions_WhenEnabledRolesEmpty_UsesDefaultRolesAndOverridesWhenConfigured()
    {
        var defaults = new WorkerOptions();
        Assert.Equal(3, defaults.EffectiveRoles.Count);

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Worker:EnabledRoles:0"] = "OutboxRelay",
            })
            .Build();

        var bound = new WorkerOptions();
        config.GetSection(WorkerOptions.SectionName).Bind(bound);

        Assert.Single(bound.EffectiveRoles);
        Assert.Equal("OutboxRelay", bound.EffectiveRoles[0]);
    }

    [Fact]
    public void AuthOptionsValidator_Should_Require_Valid_Base64_At_Least_32_Bytes()
    {
        var valid = new AuthOptions
        {
            ApiKeyHmacPepper = ValidAesKeyBase64,
            JwtSigningKey = ValidAesKeyBase64,
            JwtIssuer = "SmkDoc",
            JwtAudience = "SmkDoc.Portal",
        };
        Assert.True(new AuthOptionsValidator().Validate(null, valid).Succeeded);

        var nonBase64 = new AuthOptions
        {
            ApiKeyHmacPepper = "not-valid-base64-even-though-longer-than-32-chars!!!",
            JwtSigningKey = Convert.ToBase64String(new byte[16]),
            JwtIssuer = "SmkDoc",
            JwtAudience = "SmkDoc.Portal",
        };
        var failResult = new AuthOptionsValidator().Validate(null, nonBase64);
        Assert.True(failResult.Failed);
        Assert.NotNull(failResult.Failures);
        Assert.Equal(2, failResult.Failures.Count());
    }

    [Fact]
    public void WorkerOptionsValidator_Should_Reject_Unsupported_Role_Names()
    {
        var valid = new WorkerOptions();
        valid.EnabledRoles.Add("OutboxRelay");
        Assert.True(new WorkerOptionsValidator().Validate(null, valid).Succeeded);

        var invalid = new WorkerOptions();
        invalid.EnabledRoles.Add("UnknownWorkerRole");
        Assert.True(new WorkerOptionsValidator().Validate(null, invalid).Failed);
    }
}
