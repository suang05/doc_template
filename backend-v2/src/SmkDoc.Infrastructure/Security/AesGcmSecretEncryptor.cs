using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Infrastructure.Configuration;

namespace SmkDoc.Infrastructure.Security;

public sealed class AesGcmSecretEncryptor(IOptions<EncryptionOptions> options) : ISecretEncryptor
{
    private const int NonceSizeBytes = 12;
    private const int TagSizeBytes = 16;

    public string Encrypt(string plaintext)
    {
        var cfg = options.Value;
        var keyId = cfg.ActiveKeyId;
        var keyBytes = ResolveKeyBytes(cfg, keyId);

        var plaintextBytes = Encoding.UTF8.GetBytes(plaintext);
        var nonce = new byte[NonceSizeBytes];
        RandomNumberGenerator.Fill(nonce);

        var cipherBytes = new byte[plaintextBytes.Length];
        var tag = new byte[TagSizeBytes];

        using var aes = new AesGcm(keyBytes, TagSizeBytes);
        aes.Encrypt(nonce, plaintextBytes, cipherBytes, tag);

        var normalizedKeyId = keyId.StartsWith('v') ? keyId : $"v{keyId}";
        return string.Join(
            ':',
            normalizedKeyId,
            Convert.ToBase64String(nonce),
            Convert.ToBase64String(cipherBytes),
            Convert.ToBase64String(tag));
    }

    public string Decrypt(string cipherText)
    {
        var parts = cipherText.Split(':');
        if (parts.Length != 4)
        {
            throw new FormatException("Encrypted secret does not match v{keyId}:{nonce}:{cipher}:{tag} format.");
        }

        var keyBytes = ResolveKeyBytes(options.Value, parts[0]);
        var nonce = Convert.FromBase64String(parts[1]);
        var cipherBytes = Convert.FromBase64String(parts[2]);
        var tag = Convert.FromBase64String(parts[3]);
        var plaintextBytes = new byte[cipherBytes.Length];

        using var aes = new AesGcm(keyBytes, TagSizeBytes);
        aes.Decrypt(nonce, cipherBytes, tag, plaintextBytes);
        return Encoding.UTF8.GetString(plaintextBytes);
    }

    private static byte[] ResolveKeyBytes(EncryptionOptions cfg, string keyId)
    {
        if (cfg.KeyRing.TryGetValue(keyId, out var base64)
            || (keyId.StartsWith('v') && cfg.KeyRing.TryGetValue(keyId[1..], out base64)))
        {
            return Convert.FromBase64String(base64.Trim());
        }

        throw new InvalidOperationException($"Encryption key '{keyId}' was not found in Security:Encryption:KeyRing.");
    }
}
