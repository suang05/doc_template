using System.Data;
using Microsoft.EntityFrameworkCore;

namespace SmkDoc.Infrastructure.Persistence.Repositories;

internal static class RlsQueryRunner
{
    public static async Task<T> RunAsync<T>(AppDbContext dbContext, Func<Task<T>> query, CancellationToken ct)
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
