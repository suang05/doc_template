using System.Diagnostics.CodeAnalysis;

namespace SmkDoc.Api.Contracts.Identity;

[ExcludeFromCodeCoverage]
public sealed record CreateManagementUserRequest
{
    public required string Email { get; init; }

    public required string Password { get; init; }

    public required string DisplayName { get; init; }

    public required string SystemRole { get; init; }
}
