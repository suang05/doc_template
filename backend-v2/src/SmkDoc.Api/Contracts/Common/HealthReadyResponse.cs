using System.Diagnostics.CodeAnalysis;

namespace SmkDoc.Api.Contracts.Common;

[ExcludeFromCodeCoverage]
public sealed record HealthCheckEntryResponse(
    string Status,
    double DurationMs,
    string? Description);

[ExcludeFromCodeCoverage]
public sealed record HealthReadyResponse(
    string Status,
    double TotalDurationMs,
    IReadOnlyDictionary<string, HealthCheckEntryResponse> Checks);
