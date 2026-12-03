using SmkDoc.Domain.Common;
using SmkDoc.Domain.Integration.Events;

namespace SmkDoc.Domain.Integration;

public sealed class Dataset : AggregateRoot<DatasetId>, IMustHaveTenant
{
    private Dataset()
    {
    }

    public TenantId TenantId { get; private init; }

    public DataConnectionId DataConnectionId { get; private set; }

    public DatasetAlias Alias { get; private init; } = null!;

    public string Name { get; private set; } = string.Empty;

    public string SqlQueryTemplate { get; private set; } = string.Empty;

    public string ParameterSchema { get; private set; } = "{}";

    public int CacheTtlSeconds { get; private set; }

    public static Dataset Create(DatasetCreationInput input, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(input);
        Guard.NotEmpty(input.DataConnectionId.Value);

        var dataset = new Dataset
        {
            Id = DatasetId.New(),
            TenantId = input.TenantId,
            DataConnectionId = input.DataConnectionId,
            Alias = input.Alias,
            Name = Guard.NotNullOrWhiteSpace(input.Name, 160),
            SqlQueryTemplate = Guard.NotNullOrWhiteSpace(input.SqlQueryTemplate, 32_000),
            ParameterSchema = NormalizeSchema(input.ParameterSchemaJson),
            CacheTtlSeconds = Guard.InRange(input.CacheTtlSeconds, 0, 86_400),
        };
        dataset.InitializeRoot(now);
        return dataset;
    }

    public void Update(DatasetUpdateInput input, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(input);
        EnsureVersionMatches(input.ExpectedVersion);
        Guard.NotEmpty(input.DataConnectionId.Value);

        DataConnectionId = input.DataConnectionId;
        Name = Guard.NotNullOrWhiteSpace(input.Name, 160);
        SqlQueryTemplate = Guard.NotNullOrWhiteSpace(input.SqlQueryTemplate, 32_000);
        ParameterSchema = NormalizeSchema(input.ParameterSchemaJson);
        CacheTtlSeconds = Guard.InRange(input.CacheTtlSeconds, 0, 86_400);
        SetUpdated(now);

        AddDomainEvent(new DatasetUpdatedDomainEvent
        {
            EventId = Guid.CreateVersion7(),
            DatasetId = Id,
            TenantId = TenantId,
            Alias = Alias.Value,
            OccurredAt = now,
        });
    }

    private static string NormalizeSchema(string? raw) =>
        string.IsNullOrWhiteSpace(raw) ? "{}" : Guard.NotNullOrWhiteSpace(raw, 100_000);
}
