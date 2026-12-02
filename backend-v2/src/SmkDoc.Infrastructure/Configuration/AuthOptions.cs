using System.ComponentModel.DataAnnotations;

namespace SmkDoc.Infrastructure.Configuration;

public sealed class AuthOptions
{
    public const string SectionName = "Security:Auth";

    [Required]
    [MinLength(32)]
    public string ApiKeyHmacPepper { get; init; } = string.Empty;

    [Required]
    [MinLength(32)]
    public string JwtSigningKey { get; init; } = string.Empty;

    [Required]
    public string JwtIssuer { get; init; } = string.Empty;

    [Required]
    public string JwtAudience { get; init; } = string.Empty;

    [Range(1, 60)]
    public int AccessTokenMinutes { get; init; } = 15;

    [Range(1, 90)]
    public int RefreshTokenDays { get; init; } = 7;
}
