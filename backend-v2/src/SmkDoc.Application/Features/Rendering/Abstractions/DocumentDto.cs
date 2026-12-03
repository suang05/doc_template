using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed record DocumentDto : IVersionedDto
{
    public required Guid Id { get; init; }

    public required string DocumentRef { get; init; }

    public required Guid TemplateId { get; init; }

    public required int LatestVersionNumber { get; init; }

    public required IReadOnlyList<DocumentVersionDto> Versions { get; init; }

    public required long Version { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset UpdatedAt { get; init; }
}
