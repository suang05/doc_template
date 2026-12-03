using System.Data;
using Microsoft.EntityFrameworkCore;
using SmkDoc.Domain.Authoring;

namespace SmkDoc.Infrastructure.Persistence.Repositories;

public sealed class FontRepository(AppDbContext dbContext) : IFontRepository
{
    public Task<Font?> FindByIdAsync(FontId id, CancellationToken ct) =>
        RunInRlsTxAsync(() => dbContext.Fonts.SingleOrDefaultAsync(f => f.Id == id, ct), ct);

    public Task<bool> ExistsBySlugAsync(FontSlug slug, CancellationToken ct) =>
        RunInRlsTxAsync(() => dbContext.Fonts.AnyAsync(f => f.Slug == slug, ct), ct);

    public void Add(Font font) => dbContext.Fonts.Add(font);

    public void Remove(Font font) => dbContext.Fonts.Remove(font);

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
