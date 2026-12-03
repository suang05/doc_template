using System.Data;
using Microsoft.EntityFrameworkCore;
using SmkDoc.Domain.Authoring;

namespace SmkDoc.Infrastructure.Persistence.Repositories;

public sealed class TemplateRepository(AppDbContext dbContext) : ITemplateRepository
{
    public Task<Template?> FindByIdAsync(TemplateId id, CancellationToken ct) =>
        RunInRlsTxAsync(() => dbContext.Templates.SingleOrDefaultAsync(t => t.Id == id, ct), ct);

    public Task<Template?> FindByIdWithVersionsAsync(TemplateId id, CancellationToken ct) =>
        RunInRlsTxAsync(
            () => dbContext.Templates
                .Include(t => t.Versions)
                .SingleOrDefaultAsync(t => t.Id == id, ct),
            ct);

    public Task<bool> ExistsBySlugAsync(TemplateSlug slug, CancellationToken ct) =>
        RunInRlsTxAsync(() => dbContext.Templates.AnyAsync(t => t.Slug == slug, ct), ct);

    public Task<int> CountActiveAsync(CancellationToken ct) =>
        RunInRlsTxAsync(() => dbContext.Templates.CountAsync(t => t.IsActive, ct), ct);

    public async Task<int> GetTenantMaxTemplatesLimitAsync(CancellationToken ct)
    {
        var tenantId = dbContext.CurrentTenantId;
        if (tenantId is null)
        {
            return 100;
        }

        var tenant = await dbContext.Tenants
            .AsNoTracking()
            .SingleOrDefaultAsync(t => t.Id == tenantId.Value, ct);

        return tenant?.Quota.MaxTemplatesPerTenant ?? 100;
    }

    public void Add(Template entity) => dbContext.Templates.Add(entity);

    public void Remove(Template entity) => dbContext.Templates.Remove(entity);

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
