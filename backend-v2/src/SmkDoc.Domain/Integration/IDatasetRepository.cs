namespace SmkDoc.Domain.Integration;

public interface IDatasetRepository
{
    Task<Dataset?> FindByIdAsync(DatasetId id, CancellationToken ct);

    Task<bool> ExistsByAliasAsync(DatasetAlias datasetAlias, CancellationToken ct);

    Task<bool> ConnectionExistsAsync(DataConnectionId connectionId, CancellationToken ct);

    void Add(Dataset dataset);

    void Remove(Dataset dataset);
}
