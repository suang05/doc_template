using System.Diagnostics.CodeAnalysis;

namespace SmkDoc.Api.Contracts.Common;

[ExcludeFromCodeCoverage]
public sealed record HealthCheckEntryResponse(
    string Status,
    double DurationMs,
    string? Description);
