using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed record DataBindingInput
{
    public required Guid TenantId { get; init; }

    public required ReadOnlyMemory<byte> VariablesUtf8 { get; init; }

    public ReadOnlyMemory<byte>? DatasetParamsUtf8 { get; init; }

    public string? VariableSchemaJson { get; init; }

    public IReadOnlyList<DatasetBindingDto>? DatasetBindings { get; init; }

    public bool IsPreviewMode { get; init; }
}
