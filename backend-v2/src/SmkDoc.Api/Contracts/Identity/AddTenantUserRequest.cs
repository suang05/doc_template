using System.Diagnostics.CodeAnalysis;

namespace SmkDoc.Api.Contracts.Identity;

[ExcludeFromCodeCoverage]
public sealed record AddTenantUserRequest
{
    public required string Email { get; init; }

    public required string TenantRole { get; init; }

    public string? DisplayName { get; init; }

    public string? InitialPassword { get; init; }
}
