using SmkDoc.Domain.Common;

namespace SmkDoc.Domain.Integration;

public sealed record DatasetCreationInput
{
    public required TenantId TenantId { get; init; }

    public required DataConnectionId DataConnectionId { get; init; }

    public required DatasetAlias Alias { get; init; }

    public required string Name { get; init; }

    public required string SqlQueryTemplate { get; init; }

    public string? ParameterSchemaJson { get; init; }

    public int CacheTtlSeconds { get; init; }
}
