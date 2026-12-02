using System.Diagnostics.CodeAnalysis;

namespace SmkDoc.Api.Contracts.Identity;

[ExcludeFromCodeCoverage]
public sealed record LoginRequest
{
    public required string Email { get; init; }

    public required string Password { get; init; }
}
