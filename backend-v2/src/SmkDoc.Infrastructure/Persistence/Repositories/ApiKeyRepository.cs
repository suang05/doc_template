using System.Data;
using Microsoft.EntityFrameworkCore;
using SmkDoc.Domain.Identity;

namespace SmkDoc.Infrastructure.Persistence.Repositories;

public sealed class ApiKeyRepository(AppDbContext dbContext) : IApiKeyRepository
{
    public async Task<ApiKey?> FindByIdAsync(ApiKeyId id, CancellationToken ct)
    {
        var ownedTx = dbContext.Database.CurrentTransaction is null
            ? await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct)
            : null;
        try
        {
            var key = await dbContext.ApiKeys.SingleOrDefaultAsync(k => k.Id == id, ct);
            if (ownedTx is not null)
            {
                await ownedTx.CommitAsync(ct);
            }

            return key;
        }
        finally
        {
            if (ownedTx is not null)
            {
                await ownedTx.DisposeAsync();
            }
        }
    }

    public void Add(ApiKey apiKey) => dbContext.ApiKeys.Add(apiKey);
}
