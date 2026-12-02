using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Infrastructure.Configuration;

namespace SmkDoc.Infrastructure.Security;

public sealed class JwtTokenIssuer(
    IOptions<AuthOptions> options,
    TimeProvider timeProvider) : ITokenIssuer
{
    public IssuedAccessToken IssueAccessToken(UserTokenSubject subject)
    {
        var cfg = options.Value;
        var now = timeProvider.GetUtcNow();
        var expires = now.AddMinutes(cfg.AccessTokenMinutes);

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(cfg.JwtSigningKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        Claim[] claims =
        [
            new(JwtRegisteredClaimNames.Sub, subject.UserId.ToString("D")),
            new(JwtRegisteredClaimNames.Email, subject.Email),
            new(JwtRegisteredClaimNames.Name, subject.DisplayName),
            new(JwtRegisteredClaimNames.Jti, Guid.CreateVersion7().ToString("D")),
            new(ClaimTypes.Role, subject.SystemRole),
            new("system_role", subject.SystemRole),
            new("auth_channel", "portal_jwt"),
        ];

        var token = new JwtSecurityToken(
            issuer: cfg.JwtIssuer,
            audience: cfg.JwtAudience,
            claims: claims,
            notBefore: now.UtcDateTime,
            expires: expires.UtcDateTime,
            signingCredentials: credentials);

        var jwt = new JwtSecurityTokenHandler().WriteToken(token);
        return new IssuedAccessToken(jwt, cfg.AccessTokenMinutes * 60);
    }

    public GeneratedRefreshToken GenerateRefreshToken()
    {
        Span<byte> randomBytes = stackalloc byte[32];
        RandomNumberGenerator.Fill(randomBytes);
        var rawToken = Convert.ToBase64String(randomBytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

        var hashHex = HashRefreshToken(rawToken);
        var expiresAt = timeProvider.GetUtcNow().AddDays(options.Value.RefreshTokenDays);
        return new GeneratedRefreshToken(rawToken, hashHex, expiresAt);
    }

    public string HashRefreshToken(string rawToken)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
        return Convert.ToHexStringLower(hash);
    }
}
