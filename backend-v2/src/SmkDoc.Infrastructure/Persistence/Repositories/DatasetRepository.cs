using Microsoft.EntityFrameworkCore;
using SmkDoc.Domain.Integration;

namespace SmkDoc.Infrastructure.Persistence.Repositories;

public sealed class DatasetRepository(AppDbContext dbContext) : IDatasetRepository
{
    public Task<Dataset?> FindByIdAsync(DatasetId id, CancellationToken ct) =>
        RlsQueryRunner.RunAsync(dbContext, () => dbContext.Datasets.SingleOrDefaultAsync(d => d.Id == id, ct), ct);

    public Task<bool> ExistsByAliasAsync(DatasetAlias datasetAlias, CancellationToken ct) =>
        RlsQueryRunner.RunAsync(dbContext, () => dbContext.Datasets.AnyAsync(d => d.Alias == datasetAlias, ct), ct);

    public Task<bool> ConnectionExistsAsync(DataConnectionId connectionId, CancellationToken ct) =>
        RlsQueryRunner.RunAsync(dbContext, () => dbContext.DataConnections.AnyAsync(c => c.Id == connectionId, ct), ct);

    public void Add(Dataset dataset) => dbContext.Datasets.Add(dataset);

    public void Remove(Dataset dataset) => dbContext.Datasets.Remove(dataset);
}
