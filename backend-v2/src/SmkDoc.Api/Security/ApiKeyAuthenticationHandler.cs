using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Identity.Abstractions;

namespace SmkDoc.Api.Security;

public sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IApiKeyCrypto apiKeyCrypto,
    IApiKeyAuthenticator apiKeyAuthenticator)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    private const string HeaderPrefix = "ApiKey ";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var authHeader = Request.Headers.Authorization.ToString();
        if (string.IsNullOrWhiteSpace(authHeader)
            || !authHeader.StartsWith(HeaderPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        var rawKey = authHeader[HeaderPrefix.Length..].Trim();
        if (!apiKeyCrypto.TryParseHeaderKey(rawKey, out var keyPrefix, out var secret))
        {
            return AuthenticateResult.Fail("Invalid API key format.");
        }

        var record = await apiKeyAuthenticator.ResolveByPrefixAsync(keyPrefix, Context.RequestAborted);
        if (record is null || record.RevokedAt is not null)
        {
            return AuthenticateResult.Fail("API key is invalid or revoked.");
        }

        if (record.ExpiresAt is { } expiresAt && expiresAt <= TimeProvider.GetUtcNow())
        {
            return AuthenticateResult.Fail("API key has expired.");
        }

        if (!apiKeyCrypto.VerifySecret(secret, record.SecretHmacHash))
        {
            return AuthenticateResult.Fail("API key secret verification failed.");
        }

        Claim[] claims =
        [
            new(AuthClaimTypes.AuthChannel, AuthClaimTypes.ApiKeyChannel),
            new(AuthClaimTypes.ApiKeyId, record.Id.ToString("D")),
            new(AuthClaimTypes.ApiKeyTenantId, record.TenantId.ToString("D")),
            new(AuthClaimTypes.ApiKeyPrefix, keyPrefix),
            new(AuthClaimTypes.ApiKeyScope, record.Scope),
        ];

        var identity = new ClaimsIdentity(claims, Scheme.Name);
        var principal = new ClaimsPrincipal(identity);
        return AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties) =>
        ProblemDetailsWriter.WriteUnauthorizedAsync(
            Context,
            "Authentication credentials are missing, expired, or invalid.");
}
