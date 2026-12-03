using System.Data;
using Microsoft.EntityFrameworkCore;
using SmkDoc.Domain.Integration;

namespace SmkDoc.Infrastructure.Persistence.Repositories;

public sealed class DatasetRepository(AppDbContext dbContext) : IDatasetRepository
{
    public Task<Dataset?> FindByIdAsync(DatasetId id, CancellationToken ct) =>
        RunInRlsTxAsync(() => dbContext.Datasets.SingleOrDefaultAsync(d => d.Id == id, ct), ct);

    public Task<bool> ExistsByAliasAsync(DatasetAlias datasetAlias, CancellationToken ct) =>
        RunInRlsTxAsync(() => dbContext.Datasets.AnyAsync(d => d.Alias == datasetAlias, ct), ct);

    public Task<bool> ConnectionExistsAsync(DataConnectionId connectionId, CancellationToken ct) =>
        RunInRlsTxAsync(() => dbContext.DataConnections.AnyAsync(c => c.Id == connectionId, ct), ct);

    public void Add(Dataset dataset) => dbContext.Datasets.Add(dataset);

    public void Remove(Dataset dataset) => dbContext.Datasets.Remove(dataset);

    private async Task<T> RunInRlsTxAsync<T>(Func<Task<T>> query, CancellationToken ct)
    {
        var ownedTx = dbContext.Database.CurrentTransaction is null
            ? await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct)
            : null;
        try
        {
            var result = await query();
            if (ownedTx is not null)
            {
                await ownedTx.CommitAsync(ct);
            }

            return result;
        }
        finally
        {
            if (ownedTx is not null)
            {
                await ownedTx.DisposeAsync();
            }
        }
    }
}
