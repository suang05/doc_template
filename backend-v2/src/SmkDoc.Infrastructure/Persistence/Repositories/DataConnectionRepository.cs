using System.Data;
using Microsoft.EntityFrameworkCore;
using SmkDoc.Domain.Integration;

namespace SmkDoc.Infrastructure.Persistence.Repositories;

public sealed class DataConnectionRepository(AppDbContext dbContext) : IDataConnectionRepository
{
    public Task<DataConnection?> FindByIdAsync(DataConnectionId id, CancellationToken ct) =>
        RunInRlsTxAsync(() => dbContext.DataConnections.SingleOrDefaultAsync(c => c.Id == id, ct), ct);

    public Task<bool> ExistsByNameAsync(string name, DataConnectionId? excludeId, CancellationToken ct) =>
        RunInRlsTxAsync(
            () => dbContext.DataConnections.AnyAsync(
                c => c.Name == name && (excludeId == null || c.Id != excludeId.Value),
                ct),
            ct);

    public Task<bool> HasDependentDatasetsAsync(DataConnectionId id, CancellationToken ct) =>
        RunInRlsTxAsync(() => dbContext.Datasets.AnyAsync(d => d.DataConnectionId == id, ct), ct);

    public void Add(DataConnection connection) => dbContext.DataConnections.Add(connection);

    public void Remove(DataConnection connection) => dbContext.DataConnections.Remove(connection);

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
