using SmkDoc.Domain.Common;

namespace SmkDoc.Domain.Tenancy;

public interface ITenantRepository
{
    Task<Tenant?> FindByIdAsync(TenantId id, CancellationToken ct);

    Task<bool> ExistsBySlugAsync(TenantSlug slug, CancellationToken ct);

    void Add(Tenant tenant);
}
