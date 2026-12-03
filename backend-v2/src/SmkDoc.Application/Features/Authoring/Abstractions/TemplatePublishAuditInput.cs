using SmkDoc.Domain.Authoring;

namespace SmkDoc.Application.Features.Authoring.Abstractions;

public sealed record TemplatePublishAuditInput
{
    public required string StorageKey { get; init; }

    public required TemplateFormat Format { get; init; }

    public required string VariableSchemaJson { get; init; }

    public required IReadOnlyList<DatasetBindingDto> DatasetBindings { get; init; }
}
