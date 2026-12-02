using System.Diagnostics.CodeAnalysis;

namespace SmkDoc.Application.Features.Identity.Abstractions;

[ExcludeFromCodeCoverage]
public sealed record UserTenantMembershipDto
{
    public required Guid TenantId { get; init; }

    public required string TenantSlug { get; init; }

    public required string TenantName { get; init; }

    public required string TenantStatus { get; init; }

    public required string TenantRole { get; init; }
}
