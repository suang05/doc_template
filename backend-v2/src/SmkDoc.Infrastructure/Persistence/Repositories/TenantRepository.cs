using Microsoft.EntityFrameworkCore;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Tenancy;

namespace SmkDoc.Infrastructure.Persistence.Repositories;

public sealed class TenantRepository(AppDbContext dbContext) : ITenantRepository
{
    public Task<Tenant?> FindByIdAsync(TenantId id, CancellationToken ct) =>
        dbContext.Tenants.SingleOrDefaultAsync(t => t.Id == id, ct);

    public Task<bool> ExistsBySlugAsync(TenantSlug slug, CancellationToken ct) =>
        dbContext.Tenants.AnyAsync(t => t.Slug == slug, ct);

    public void Add(Tenant tenant) => dbContext.Tenants.Add(tenant);
}
