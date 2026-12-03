using System.Diagnostics.CodeAnalysis;

namespace SmkDoc.Application.Features.Integration.Abstractions;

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
