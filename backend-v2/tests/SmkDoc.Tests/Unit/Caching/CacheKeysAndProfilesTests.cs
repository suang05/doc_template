using Microsoft.Extensions.Caching.Hybrid;
using SmkDoc.Infrastructure.Caching;
using Xunit;

namespace SmkDoc.Tests.Unit.Caching;

public sealed class CacheKeysAndProfilesTests
{
    [Fact]
    public void CacheKeys_ProduceCanonicalKeyFormats()
    {
        var tenantId = Guid.Parse("0195f3e0-7c1a-7000-8000-000000000001");
        var datasetId = Guid.Parse("0195f3e0-7c1a-7000-8000-000000000002");

        Assert.Equal("auth:key:abc123456789", CacheKeys.AuthKey("abc123456789"));
        Assert.Equal("tenant:status:0195f3e0-7c1a-7000-8000-000000000001", CacheKeys.TenantStatus(tenantId));
        Assert.Equal("tpl:pub:0195f3e0-7c1a-7000-8000-000000000001:invoice", CacheKeys.PublishedTemplate(tenantId, "invoice"));
        Assert.Equal("font:cat:0195f3e0-7c1a-7000-8000-000000000001", CacheKeys.FontCatalog(tenantId));
        Assert.Equal("ds:0195f3e0-7c1a-7000-8000-000000000001:0195f3e0-7c1a-7000-8000-000000000002:v3:deadbeef", CacheKeys.DatasetResult(tenantId, datasetId, 3, "deadbeef"));
        Assert.Equal("ds-tag:0195f3e0-7c1a-7000-8000-000000000001:0195f3e0-7c1a-7000-8000-000000000002", CacheKeys.DatasetTag(tenantId, datasetId));
    }

    [Fact]
    public void CacheEntryProfiles_TierASecurity_DisablesLocalCache()
    {
        var options = CacheEntryProfiles.TierASecurity;

        Assert.NotNull(options.Flags);
        Assert.True(options.Flags.Value.HasFlag(HybridCacheEntryFlags.DisableLocalCache));
        Assert.Equal(TimeSpan.FromMinutes(10), options.Expiration);
    }

    [Fact]
    public void BuildRedisConfiguration_EnforcesNonAbortingFastTimeouts()
    {
        var config = CachingServiceExtensions.BuildRedisConfiguration("localhost:6379");

        Assert.False(config.AbortOnConnectFail);
        Assert.Equal(1000, config.ConnectTimeout);
        Assert.Equal(500, config.SyncTimeout);
        Assert.Equal(500, config.AsyncTimeout);
    }
}
