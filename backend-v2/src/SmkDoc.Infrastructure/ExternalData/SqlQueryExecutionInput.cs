using SmkDoc.Infrastructure.Security;

namespace SmkDoc.Infrastructure.ExternalData;

public sealed record SqlQueryExecutionInput
{
    public required string PlainConnectionString { get; init; }

    public required ValidatedEndpoint Endpoint { get; init; }

    public required string Sql { get; init; }

    public required IReadOnlyDictionary<string, object?> Parameters { get; init; }

    public required int MaxRows { get; init; }
}
