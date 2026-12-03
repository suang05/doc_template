namespace SmkDoc.Domain.Authoring;

public sealed record TemplateUpdateInput
{
    public required string Name { get; init; }

    public string? Category { get; init; }

    public int? DraftVersionNumber { get; init; }

    public string? VariableSchemaJson { get; init; }

    public RenderProfile? RenderProfile { get; init; }

    public IReadOnlyList<DatasetBinding>? DatasetBindings { get; init; }

    public required long ExpectedVersion { get; init; }
}
