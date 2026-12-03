using MediatR;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.AddTemplateVersion;

public sealed record AddTemplateVersionCommand : IRequest<TemplateVersionDto>
{
    public required Guid TemplateId { get; init; }

    public required string FileName { get; init; }

    public required Stream FileContent { get; init; }

    public string? VariableSchemaJson { get; init; }

    public RenderProfileDto? RenderProfile { get; init; }

    public IReadOnlyList<DatasetBindingDto>? DatasetBindings { get; init; }
}
