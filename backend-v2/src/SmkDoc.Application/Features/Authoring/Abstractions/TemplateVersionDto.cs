using System.Diagnostics.CodeAnalysis;

namespace SmkDoc.Application.Features.Authoring.Abstractions;

[ExcludeFromCodeCoverage]
public sealed record TemplateVersionDto
{
    public required Guid Id { get; init; }

    public required int VersionNumber { get; init; }

    public required string Format { get; init; }

    public required string Status { get; init; }

    public required string Sha256Hex { get; init; }

    public required string VariableSchema { get; init; }

    public required RenderProfileDto RenderProfile { get; init; }

    public required IReadOnlyList<DatasetBindingDto> DatasetBindings { get; init; }

    public DateTimeOffset? PublishedAt { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
