using System.Diagnostics.CodeAnalysis;

namespace SmkDoc.Application.Features.Identity.Abstractions;

[ExcludeFromCodeCoverage]
public sealed record AuthTokensDto
{
    public required string AccessToken { get; init; }

    public required string RefreshToken { get; init; }

    public required int ExpiresInSeconds { get; init; }

    public required CurrentUserDto User { get; init; }
}
