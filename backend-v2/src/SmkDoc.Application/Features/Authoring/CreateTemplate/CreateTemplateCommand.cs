using MediatR;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.CreateTemplate;

public sealed record CreateTemplateCommand : IRequest<TemplateDto>
{
    public required string Slug { get; init; }

    public required string Name { get; init; }

    public string? Category { get; init; }

    public required string FileName { get; init; }

    public required Stream FileContent { get; init; }

    public string? VariableSchemaJson { get; init; }

    public RenderProfileDto? RenderProfile { get; init; }

    public IReadOnlyList<DatasetBindingDto>? DatasetBindings { get; init; }
}
