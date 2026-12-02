using Microsoft.Extensions.Options;

namespace SmkDoc.Infrastructure.Configuration;

public sealed class AuthOptionsValidator : IValidateOptions<AuthOptions>
{
    private const int MinKeyBytes = 32;

    public ValidateOptionsResult Validate(string? name, AuthOptions options)
    {
        var failures = new List<string>();
        ValidateBase64Secret(options.ApiKeyHmacPepper, nameof(AuthOptions.ApiKeyHmacPepper), failures);
        ValidateBase64Secret(options.JwtSigningKey, nameof(AuthOptions.JwtSigningKey), failures);

        return failures.Count > 0
            ? ValidateOptionsResult.Fail(failures)
            : ValidateOptionsResult.Success;
    }

    private static void ValidateBase64Secret(string value, string propertyName, List<string> failures)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            failures.Add($"Security:Auth:{propertyName} is required.");
            return;
        }

        var buffer = new byte[value.Length];
        if (!Convert.TryFromBase64String(value, buffer, out var bytesWritten) || bytesWritten < MinKeyBytes)
        {
            failures.Add($"Security:Auth:{propertyName} must be valid Base64 decoding to at least {MinKeyBytes} random bytes.");
        }
    }
}
