using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Infrastructure.Persistence;
using SmkDoc.Infrastructure.Persistence.Repositories;

namespace SmkDoc.Infrastructure.Caching;

public sealed class CachedFontCatalogReader(
    AppDbContext dbContext,
    HybridCache hybridCache) : IFontCatalogReader
{
    private static readonly HybridCacheEntryOptions TierBOptions = new()
    {
        LocalCacheExpiration = TimeSpan.FromMinutes(5),
        Expiration = TimeSpan.FromHours(1),
    };

    public async Task<IReadOnlyList<TenantFontAsset>> ListTenantFontsAsync(Guid tenantId, CancellationToken ct)
    {
        var cacheKey = CacheKeys.FontCatalog(tenantId);
        var list = await hybridCache.GetOrCreateAsync(
            cacheKey,
            async token => await RlsQueryRunner.RunAsync(
                dbContext,
                () => dbContext.Fonts
                    .AsNoTracking()
                    .OrderBy(f => f.FamilyName)
                    .ThenBy(f => f.Weight)
                    .Select(f => new TenantFontAsset
                    {
                        FontId = f.Id.Value,
                        Slug = f.Slug.Value,
                        FileExt = f.FileExt,
                        FamilyName = f.FamilyName,
                        Weight = f.Weight,
                        Style = f.Style,
                        StorageKey = f.StorageKey,
                        Sha256Hex = f.Sha256Hex.Value,
                    })
                    .ToListAsync(token),
                token),
            TierBOptions,
            cancellationToken: ct);

        return list;
    }
}
