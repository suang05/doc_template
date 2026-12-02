using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Infrastructure.Configuration;
using SmkDoc.Infrastructure.Security;
using Xunit;

namespace SmkDoc.Tests.Unit.Identity;

public sealed class CryptoPrimitivesTests
{
    [Fact]
    public void AesGcmSecretEncryptor_Should_RoundTrip_Support_Key_Rotation_And_Reject_Tampering()
    {
        var keyV1 = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var keyV2 = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

        var optsV1 = new EncryptionOptions { ActiveKeyId = "v1" };
        optsV1.KeyRing["v1"] = keyV1;
        var encryptorV1 = new AesGcmSecretEncryptor(Options.Create(optsV1));

        var cipherV1 = encryptorV1.Encrypt("whsec_super_secret_payload");
        Assert.StartsWith("v1:", cipherV1, StringComparison.Ordinal);
        Assert.Equal("whsec_super_secret_payload", encryptorV1.Decrypt(cipherV1));

        // Rotate active key to v2 while retaining v1 for decryption
        var optsV2 = new EncryptionOptions { ActiveKeyId = "v2" };
        optsV2.KeyRing["v1"] = keyV1;
        optsV2.KeyRing["v2"] = keyV2;
        var encryptorV2 = new AesGcmSecretEncryptor(Options.Create(optsV2));

        Assert.Equal("whsec_super_secret_payload", encryptorV2.Decrypt(cipherV1));
        var cipherV2 = encryptorV2.Encrypt("whsec_rotated_secret");
        Assert.StartsWith("v2:", cipherV2, StringComparison.Ordinal);
        Assert.Equal("whsec_rotated_secret", encryptorV2.Decrypt(cipherV2));

        // Tamper with ciphertext
        var parts = cipherV2.Split(':');
        var rawCipher = Convert.FromBase64String(parts[2]);
        rawCipher[0] ^= 0xFF;
        parts[2] = Convert.ToBase64String(rawCipher);
        var tampered = string.Join(':', parts);

        Assert.ThrowsAny<CryptographicException>(() => encryptorV2.Decrypt(tampered));
    }

    [Fact]
    public void HmacApiKeyCrypto_Should_Generate_Parse_And_Verify_In_Constant_Time()
    {
        var crypto = new HmacApiKeyCrypto(Options.Create(new AuthOptions
        {
            JwtSigningKey = new string('k', 40),
            ApiKeyHmacPepper = new string('p', 40),
        }));

        var generated = crypto.Generate();
        Assert.StartsWith("smk_live_", generated.PlainTextKey, StringComparison.Ordinal);
        Assert.Equal(12, generated.KeyPrefix.Length);
        Assert.Equal(64, generated.SecretHmacHash.Length);

        var parsed = crypto.TryParseHeaderKey(generated.PlainTextKey, out var prefix, out var secret);
        Assert.True(parsed);
        Assert.Equal(generated.KeyPrefix, prefix);
        Assert.True(crypto.VerifySecret(secret, generated.SecretHmacHash));
        Assert.False(crypto.VerifySecret(secret + "x", generated.SecretHmacHash));

        Assert.False(crypto.TryParseHeaderKey("smk_test_short_key", out _, out _));
    }

    [Fact]
    public void BcryptPasswordHasher_Should_Hash_At_WorkFactor_12_And_Verify()
    {
        var hasher = new BcryptPasswordHasher();
        var hash = hasher.Hash("StrongPassw0rd!");

        Assert.Contains("$12$", hash, StringComparison.Ordinal);
        Assert.True(hasher.Verify("StrongPassw0rd!", hash));
        Assert.False(hasher.Verify("WrongPassw0rd!", hash));
    }

    [Fact]
    public void JwtTokenIssuer_Should_Issue_15Min_Jwt_With_Expected_Claims_And_Hash_Refresh_Token()
    {
        var now = new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
        var clock = new FakeTimeProvider(now);
        var issuer = new JwtTokenIssuer(
            Options.Create(new AuthOptions
            {
                JwtIssuer = "smk-doc-server",
                JwtAudience = "smk-doc-portal",
                JwtSigningKey = new string('s', 48),
                ApiKeyHmacPepper = new string('p', 40),
                AccessTokenMinutes = 15,
                RefreshTokenDays = 7,
            }),
            clock);

        var userId = Guid.CreateVersion7();
        var access = issuer.IssueAccessToken(new UserTokenSubject(userId, "admin@smk.local", "Admin", "SuperAdmin"));

        Assert.Equal(900, access.ExpiresInSeconds);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(access.AccessToken);
        Assert.Equal(userId.ToString("D"), jwt.Subject);
        Assert.Equal("SuperAdmin", jwt.Claims.First(c => c.Type == "system_role").Value);
        Assert.Equal("portal_jwt", jwt.Claims.First(c => c.Type == "auth_channel").Value);
        Assert.Equal(now.AddMinutes(15).UtcDateTime, jwt.ValidTo);

        var refresh = issuer.GenerateRefreshToken();
        Assert.Equal(64, refresh.TokenHashHex.Length);
        Assert.Equal(refresh.TokenHashHex, issuer.HashRefreshToken(refresh.RawToken));
        Assert.Equal(now.AddDays(7), refresh.ExpiresAt);
    }
}
