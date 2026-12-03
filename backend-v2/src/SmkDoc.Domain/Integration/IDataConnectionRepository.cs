namespace SmkDoc.Domain.Integration;

public interface IDataConnectionRepository
{
    Task<DataConnection?> FindByIdAsync(DataConnectionId id, CancellationToken ct);

    Task<bool> ExistsByNameAsync(string name, DataConnectionId? excludeId, CancellationToken ct);

    Task<bool> HasDependentDatasetsAsync(DataConnectionId id, CancellationToken ct);

    void Add(DataConnection connection);

    void Remove(DataConnection connection);
}
