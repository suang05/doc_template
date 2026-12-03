using System.Diagnostics.CodeAnalysis;
using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Features.Integration.Abstractions;

[ExcludeFromCodeCoverage]
public sealed record DataConnectionDto : IVersionedDto
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public required string Provider { get; init; }

    public required bool IsActive { get; init; }

    public required bool HasCredentialsConfigured { get; init; }

    public required long Version { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset UpdatedAt { get; init; }
}
