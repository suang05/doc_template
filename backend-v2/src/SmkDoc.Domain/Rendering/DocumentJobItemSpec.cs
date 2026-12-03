namespace SmkDoc.Domain.Rendering;

public sealed record DocumentJobItemSpec
{
    public required int ItemIndex { get; init; }

    public required string DocumentRef { get; init; }

    public required string VariablesJson { get; init; }
}
