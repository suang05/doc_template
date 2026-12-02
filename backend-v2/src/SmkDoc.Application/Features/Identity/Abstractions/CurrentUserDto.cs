using System.Diagnostics.CodeAnalysis;

namespace SmkDoc.Application.Features.Identity.Abstractions;

[ExcludeFromCodeCoverage]
public sealed record CurrentUserDto
{
    public required Guid Id { get; init; }

    public required string Email { get; init; }

    public required string DisplayName { get; init; }

    public required string SystemRole { get; init; }

    public required bool IsActive { get; init; }
}
