namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed record BoundDataContext
{
    public required IReadOnlyDictionary<string, object?> RootVariables { get; init; }

    public required IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyDictionary<string, object?>>> Datasets { get; init; }

    public required bool StrictVariables { get; init; }
}
