namespace SmkDoc.Domain.Integration;

public sealed record DatasetUpdateInput
{
    public required DataConnectionId DataConnectionId { get; init; }

    public required string Name { get; init; }

    public required string SqlQueryTemplate { get; init; }

    public string? ParameterSchemaJson { get; init; }

    public required int CacheTtlSeconds { get; init; }

    public required long ExpectedVersion { get; init; }
}
