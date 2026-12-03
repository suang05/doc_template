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

[ExcludeFromCodeCoverage]
public sealed record ConnectivityCheckDto
{
    public required bool Reachable { get; init; }

    public required long LatencyMs { get; init; }

    public string? ServerVersion { get; init; }

    public required bool ReadOnlyVerified { get; init; }

    public string? ErrorCode { get; init; }

    public string? Message { get; init; }
}

[ExcludeFromCodeCoverage]
public sealed record DatasetDto : IVersionedDto
{
    public required Guid Id { get; init; }

    public required Guid DataConnectionId { get; init; }

    public required string Alias { get; init; }

    public required string Name { get; init; }

    public required string SqlQueryTemplate { get; init; }

    public required string ParameterSchema { get; init; }

    public required int CacheTtlSeconds { get; init; }

    public required long Version { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset UpdatedAt { get; init; }
}
