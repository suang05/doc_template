using Microsoft.Extensions.Caching.Hybrid;

namespace SmkDoc.Infrastructure.Caching;

public static class CacheEntryProfiles
{
    public static HybridCacheEntryOptions TierASecurity { get; } = new()
    {
        Expiration = TimeSpan.FromMinutes(10),
        Flags = HybridCacheEntryFlags.DisableLocalCache,
    };

    public static HybridCacheEntryOptions TierBPublishedTemplate { get; } = new()
    {
        LocalCacheExpiration = TimeSpan.FromMinutes(5),
        Expiration = TimeSpan.FromMinutes(60),
    };

    public static HybridCacheEntryOptions TierBFontCatalog { get; } = new()
    {
        LocalCacheExpiration = TimeSpan.FromMinutes(10),
        Expiration = TimeSpan.FromHours(24),
    };

    public static HybridCacheEntryOptions TierBDataset(TimeSpan ttl) => new()
    {
        LocalCacheExpiration = ttl < TimeSpan.FromSeconds(30) ? ttl : TimeSpan.FromSeconds(30),
        Expiration = ttl,
    };
}
