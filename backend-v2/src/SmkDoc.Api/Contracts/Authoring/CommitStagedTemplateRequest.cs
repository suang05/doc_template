using System.Text.Json;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Api.Contracts.Authoring;

public sealed record CommitStagedTemplateRequest
{
    public Guid? TargetTemplateId { get; init; }

    public string? Slug { get; init; }

    public string? Name { get; init; }

    public string? Category { get; init; }

    public JsonElement? VariableSchema { get; init; }

    public RenderProfileDto? RenderProfile { get; init; }

    public IReadOnlyList<DatasetBindingDto>? DatasetBindings { get; init; }
}
