using MediatR;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.CommitStagedTemplate;

public sealed record CommitStagedTemplateCommand : IRequest<TemplateDto>
{
    public required Guid StagedId { get; init; }

    public Guid? TargetTemplateId { get; init; }

    public string? Slug { get; init; }

    public string? Name { get; init; }

    public string? Category { get; init; }

    public string? VariableSchemaJson { get; init; }

    public RenderProfileDto? RenderProfile { get; init; }

    public IReadOnlyList<DatasetBindingDto>? DatasetBindings { get; init; }
}
