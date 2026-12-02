using System.Diagnostics.CodeAnalysis;
using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Features.Identity.Abstractions;

[ExcludeFromCodeCoverage]
public sealed record UserSummaryDto : IVersionedDto
{
    public required Guid Id { get; init; }

    public required string Email { get; init; }

    public required string DisplayName { get; init; }

    public required string SystemRole { get; init; }

    public required bool IsActive { get; init; }

    public required long Version { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
