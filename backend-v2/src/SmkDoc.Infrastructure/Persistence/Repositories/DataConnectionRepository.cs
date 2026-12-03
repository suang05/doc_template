using Microsoft.EntityFrameworkCore;
using SmkDoc.Domain.Integration;

namespace SmkDoc.Infrastructure.Persistence.Repositories;

public sealed class DataConnectionRepository(AppDbContext dbContext) : IDataConnectionRepository
{
    public Task<DataConnection?> FindByIdAsync(DataConnectionId id, CancellationToken ct) =>
        RlsQueryRunner.RunAsync(dbContext, () => dbContext.DataConnections.SingleOrDefaultAsync(c => c.Id == id, ct), ct);

    public Task<bool> ExistsByNameAsync(string name, DataConnectionId? excludeId, CancellationToken ct) =>
        RlsQueryRunner.RunAsync(
            dbContext,
            () => dbContext.DataConnections.AnyAsync(
                c => c.Name == name && (excludeId == null || c.Id != excludeId.Value),
                ct),
            ct);

    public Task<bool> HasDependentDatasetsAsync(DataConnectionId id, CancellationToken ct) =>
        RlsQueryRunner.RunAsync(dbContext, () => dbContext.Datasets.AnyAsync(d => d.DataConnectionId == id, ct), ct);

    public void Add(DataConnection connection) => dbContext.DataConnections.Add(connection);

    public void Remove(DataConnection connection) => dbContext.DataConnections.Remove(connection);
}
