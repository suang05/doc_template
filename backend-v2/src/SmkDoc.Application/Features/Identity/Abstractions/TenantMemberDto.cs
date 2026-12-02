using System.Diagnostics.CodeAnalysis;

namespace SmkDoc.Application.Features.Identity.Abstractions;

[ExcludeFromCodeCoverage]
public sealed record TenantMemberDto
{
    public required Guid UserId { get; init; }

    public required string Email { get; init; }

    public required string DisplayName { get; init; }

    public required string TenantRole { get; init; }

    public required bool IsActive { get; init; }

    public required DateTimeOffset JoinedAt { get; init; }
}
