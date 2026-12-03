using MediatR;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.UpdateTemplate;

public sealed record UpdateTemplateCommand : IRequest<TemplateDto>
{
    public required Guid TemplateId { get; init; }

    public required string Name { get; init; }

    public string? Category { get; init; }

    public int? DraftVersionNumber { get; init; }

    public string? VariableSchemaJson { get; init; }

    public RenderProfileDto? RenderProfile { get; init; }

    public IReadOnlyList<DatasetBindingDto>? DatasetBindings { get; init; }

    public required long ExpectedVersion { get; init; }
}
