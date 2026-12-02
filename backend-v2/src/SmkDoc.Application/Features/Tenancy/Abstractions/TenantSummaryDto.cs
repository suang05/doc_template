using System.Diagnostics.CodeAnalysis;

namespace SmkDoc.Application.Features.Tenancy.Abstractions;

[ExcludeFromCodeCoverage]
public sealed record TenantSummaryDto
{
    public required Guid Id { get; init; }

    public required string Slug { get; init; }

    public required string Name { get; init; }

    public required string Status { get; init; }

    public required long Version { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
