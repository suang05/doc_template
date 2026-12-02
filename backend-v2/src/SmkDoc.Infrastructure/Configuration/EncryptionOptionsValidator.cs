using Microsoft.Extensions.Options;

namespace SmkDoc.Infrastructure.Configuration;

public sealed class EncryptionOptionsValidator : IValidateOptions<EncryptionOptions>
{
    private const int RequiredAes256KeyBytes = 32;

    public ValidateOptionsResult Validate(string? name, EncryptionOptions options)
    {
        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.ActiveKeyId))
        {
            failures.Add("Security:Encryption:ActiveKeyId is required.");
        }

        if (options.KeyRing.Count == 0)
        {
            failures.Add("Security:Encryption:KeyRing must contain at least one AES-256-GCM key.");
            return ValidateOptionsResult.Fail(failures);
        }

        if (!string.IsNullOrWhiteSpace(options.ActiveKeyId)
            && !options.KeyRing.ContainsKey(options.ActiveKeyId))
        {
            failures.Add($"Security:Encryption:KeyRing does not contain ActiveKeyId '{options.ActiveKeyId}'.");
        }

        Span<byte> decoded = stackalloc byte[64];
        foreach (var (keyId, base64Key) in options.KeyRing)
        {
            if (string.IsNullOrWhiteSpace(base64Key))
            {
                failures.Add($"Security:Encryption:KeyRing:{keyId} must not be empty.");
                continue;
            }

            if (!Convert.TryFromBase64String(base64Key.Trim(), decoded, out var bytesWritten)
                || bytesWritten != RequiredAes256KeyBytes)
            {
                failures.Add($"Security:Encryption:KeyRing:{keyId} must be a valid Base64-encoded 32-byte key.");
            }
        }

        return failures.Count > 0
            ? ValidateOptionsResult.Fail(failures)
            : ValidateOptionsResult.Success;
    }
}
