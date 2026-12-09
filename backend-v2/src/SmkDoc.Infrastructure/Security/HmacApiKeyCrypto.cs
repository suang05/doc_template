using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Infrastructure.Configuration;

namespace SmkDoc.Infrastructure.Security;

public sealed class HmacApiKeyCrypto(IOptions<AuthOptions> options) : IApiKeyCrypto
{
    private const string PrefixTag = "smk_live_";
    private const int PrefixLength = 12;
    private const int SecretLength = 32;
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

    public GeneratedApiKey Generate()
    {
        var keyPrefix = RandomNumberGenerator.GetString(Alphabet, PrefixLength);
        var secret = RandomNumberGenerator.GetString(Alphabet, SecretLength);
        var hmacHex = ComputeHmac(secret);
        var plainTextKey = $"{PrefixTag}{keyPrefix}_{secret}";
        return new GeneratedApiKey(plainTextKey, keyPrefix, hmacHex);
    }

    public bool TryParseHeaderKey(string rawKey, out string keyPrefix, out string secret)
    {
        keyPrefix = string.Empty;
        secret = string.Empty;

        if (string.IsNullOrWhiteSpace(rawKey) || !rawKey.StartsWith(PrefixTag, StringComparison.Ordinal))
        {
            return false;
        }

        var remainder = rawKey[PrefixTag.Length..];
        var separatorIndex = remainder.IndexOf('_', StringComparison.Ordinal);
        if (separatorIndex != PrefixLength || separatorIndex + 1 >= remainder.Length)
        {
            return false;
        }

        keyPrefix = remainder[..PrefixLength];
        secret = remainder[(separatorIndex + 1)..];
        return secret.Length >= 16;
    }

    private string ComputeHmac(string secret)
    {
        var pepperBytes = Encoding.UTF8.GetBytes(options.Value.ApiKeyHmacPepper);
        var secretBytes = Encoding.UTF8.GetBytes(secret);
        var mac = HMACSHA256.HashData(pepperBytes, secretBytes);
        return Convert.ToHexStringLower(mac);
    }

    public bool VerifySecret(string secret, string expectedHmacHex)
    {
        var computed = Encoding.UTF8.GetBytes(ComputeHmac(secret));
        var expected = Encoding.UTF8.GetBytes(expectedHmacHex.Trim().ToLowerInvariant());
        return computed.Length == expected.Length
            && CryptographicOperations.FixedTimeEquals(computed, expected);
    }
}
