using System.Diagnostics.CodeAnalysis;

namespace SmkDoc.Api.Contracts.Identity;

[ExcludeFromCodeCoverage]
public sealed record RefreshTokenRequest
{
    public required string RefreshToken { get; init; }
}
