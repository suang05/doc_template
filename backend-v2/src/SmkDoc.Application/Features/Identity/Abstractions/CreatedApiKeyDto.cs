using System.Diagnostics.CodeAnalysis;
using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Features.Identity.Abstractions;

[ExcludeFromCodeCoverage]
public sealed record CreatedApiKeyDto : IVersionedDto
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public required string KeyPrefix { get; init; }

    public required string PlainTextKey { get; init; }

    public required string Scope { get; init; }

    public DateTimeOffset? ExpiresAt { get; init; }

    public required long Version { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
