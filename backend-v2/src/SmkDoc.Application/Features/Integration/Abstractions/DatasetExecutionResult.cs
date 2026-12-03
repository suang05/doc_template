namespace SmkDoc.Application.Features.Integration.Abstractions;

public sealed record DatasetExecutionResult(IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows);
