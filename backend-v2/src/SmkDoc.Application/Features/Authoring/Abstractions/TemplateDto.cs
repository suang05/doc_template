using System.Diagnostics.CodeAnalysis;
using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Features.Authoring.Abstractions;

[ExcludeFromCodeCoverage]
public sealed record TemplateDto : IVersionedDto
{
    public required Guid Id { get; init; }

    public required string Slug { get; init; }

    public required string Name { get; init; }

    public string? Category { get; init; }

    public int? PublishedVersionNumber { get; init; }

    public required bool IsActive { get; init; }

    public required IReadOnlyList<TemplateVersionDto> Versions { get; init; }

    public required long Version { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset UpdatedAt { get; init; }
}
