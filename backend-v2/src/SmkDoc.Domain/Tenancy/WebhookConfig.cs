using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Domain.Tenancy;

public sealed record WebhookConfig
{
    public string CallbackUrl { get; init; } = string.Empty;

    public string EncryptedHmacSecret { get; init; } = string.Empty;

    public bool IsEnabled { get; init; }

    public static WebhookConfig Create(
        Uri callbackUri,
        string encryptedHmacSecret,
        bool isEnabled,
        bool allowInsecureHttp = false)
    {
        ArgumentNullException.ThrowIfNull(callbackUri);
        if (!callbackUri.IsAbsoluteUri)
        {
            throw DomainValidationException.InvalidFormat(nameof(CallbackUrl), callbackUri.ToString());
        }

        var isHttps = string.Equals(callbackUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);
        var isAllowedHttp = allowInsecureHttp
            && string.Equals(callbackUri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase);

        if (!isHttps && !isAllowedHttp)
        {
            throw DomainValidationException.InvalidFormat(nameof(CallbackUrl), callbackUri.ToString());
        }

        var trimmedUrl = Guard.NotNullOrWhiteSpace(callbackUri.AbsoluteUri, 500);
        var secret = Guard.NotNullOrWhiteSpace(encryptedHmacSecret, 2000);
        return new WebhookConfig
        {
            CallbackUrl = trimmedUrl,
            EncryptedHmacSecret = secret,
            IsEnabled = isEnabled,
        };
    }
}
