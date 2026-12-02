using System.Diagnostics.CodeAnalysis;

namespace SmkDoc.Api.Contracts.Identity;

[ExcludeFromCodeCoverage]
public sealed record CreateApiKeyRequest
{
    public required string Name { get; init; }

    public required string Scope { get; init; }

    public DateTimeOffset? ExpiresAt { get; init; }
}
