using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Api.Contracts.Authoring;

public sealed record UpdateTemplateRequest
{
    [Required]
    public required string Name { get; init; }

    public string? Category { get; init; }

    public int? DraftVersionNumber { get; init; }

    public JsonElement? VariableSchema { get; init; }

    public RenderProfileDto? RenderProfile { get; init; }

    public IReadOnlyList<DatasetBindingDto>? DatasetBindings { get; init; }
}
