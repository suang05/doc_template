using System.Diagnostics.CodeAnalysis;
using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Features.Authoring.Abstractions;

[ExcludeFromCodeCoverage]
public sealed record FontDto : IVersionedDto
{
    public required Guid Id { get; init; }

    public required string Slug { get; init; }

    public required string FileExt { get; init; }

    public required string FamilyName { get; init; }

    public required int Weight { get; init; }

    public required string Style { get; init; }

    public required string Sha256Hex { get; init; }

    public required long Version { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset UpdatedAt { get; init; }
}
