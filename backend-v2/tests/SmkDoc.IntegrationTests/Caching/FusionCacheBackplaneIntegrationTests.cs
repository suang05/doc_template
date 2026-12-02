using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Infrastructure.Caching;
using SmkDoc.IntegrationTests.Fixtures;
using Xunit;

namespace SmkDoc.IntegrationTests.Caching;

[Collection("RedisIntegration")]
public sealed class FusionCacheBackplaneIntegrationTests(RedisIntegrationFixture fixture)
{
    [Fact]
    public async Task TierB_RemoveOnPodA_EvictsPodBLocalL1CacheViaRedisBackplane()
    {
        await using var podA = BuildPodServices(fixture.ConnectionString);
        await using var podB = BuildPodServices(fixture.ConnectionString);

        var cacheA = podA.GetRequiredService<HybridCache>();
        var cacheB = podB.GetRequiredService<HybridCache>();
        var key = CacheKeys.PublishedTemplate(Guid.CreateVersion7(), "invoice-v1");

        // Warm Pod A -> L2 Redis -> Pod B L1 RAM
        var initialA = await cacheA.GetOrCreateAsync(
            key,
            _ => ValueTask.FromResult("v1"),
            CacheEntryProfiles.TierBPublishedTemplate,
            cancellationToken: CancellationToken.None);
        Assert.Equal("v1", initialA);

        var podBFactoryCalls = 0;
        var initialB = await cacheB.GetOrCreateAsync(
            key,
            _ =>
            {
                podBFactoryCalls++;
                return ValueTask.FromResult("unexpected");
            },
            CacheEntryProfiles.TierBPublishedTemplate,
            cancellationToken: CancellationToken.None);
        Assert.Equal("v1", initialB);
        Assert.Equal(0, podBFactoryCalls);

        // Give Redis Pub/Sub subscription a brief settle window, then remove on Pod A
        await Task.Delay(250);
        await cacheA.RemoveAsync(key, CancellationToken.None);

        // Poll Pod B until Backplane evicts its L1 RAM and invokes factory ("v2")
        string? observed = null;
        for (var attempt = 0; attempt < 40; attempt++)
        {
            observed = await cacheB.GetOrCreateAsync(
                key,
                _ => ValueTask.FromResult("v2"),
                CacheEntryProfiles.TierBPublishedTemplate,
                cancellationToken: CancellationToken.None);

            if (string.Equals(observed, "v2", StringComparison.Ordinal))
            {
                break;
            }

            await Task.Delay(50);
        }

        Assert.Equal("v2", observed);
    }

    [Fact]
    public async Task TierA_DisableLocalCache_ReflectsL2RevocationImmediatelyWithZeroL1Staleness()
    {
        await using var podA = BuildPodServices(fixture.ConnectionString);
        await using var podB = BuildPodServices(fixture.ConnectionString);

        var cacheA = podA.GetRequiredService<HybridCache>();
        var cacheB = podB.GetRequiredService<HybridCache>();
        var key = CacheKeys.AuthKey($"prefix_{Guid.CreateVersion7():N}"[..19]);

        var first = await cacheA.GetOrCreateAsync(
            key,
            _ => ValueTask.FromResult("active"),
            CacheEntryProfiles.TierASecurity,
            cancellationToken: CancellationToken.None);
        Assert.Equal("active", first);

        var fromPodB = await cacheB.GetOrCreateAsync(
            key,
            _ => ValueTask.FromResult("should-hit-l2"),
            CacheEntryProfiles.TierASecurity,
            cancellationToken: CancellationToken.None);
        Assert.Equal("active", fromPodB);

        // Revoke on Pod A -> Pod B MUST observe revocation immediately with 0ms L1 wait
        await cacheA.RemoveAsync(key, CancellationToken.None);

        var afterRevoke = await cacheB.GetOrCreateAsync(
            key,
            _ => ValueTask.FromResult("revoked"),
            CacheEntryProfiles.TierASecurity,
            cancellationToken: CancellationToken.None);

        Assert.Equal("revoked", afterRevoke);
    }

    [Fact]
    public async Task RedisOutage_FallsBackToFactoryWithoutThrowingRedisException()
    {
        await using var offlinePod = BuildPodServices("127.0.0.1:1");
        var cache = offlinePod.GetRequiredService<HybridCache>();

        var tierBResult = await cache.GetOrCreateAsync(
            CacheKeys.FontCatalog(Guid.CreateVersion7()),
            _ => ValueTask.FromResult("db-font-catalog"),
            CacheEntryProfiles.TierBFontCatalog,
            cancellationToken: CancellationToken.None);

        var tierAResult = await cache.GetOrCreateAsync(
            CacheKeys.TenantStatus(Guid.CreateVersion7()),
            _ => ValueTask.FromResult("Active"),
            CacheEntryProfiles.TierASecurity,
            cancellationToken: CancellationToken.None);

        Assert.Equal("db-font-catalog", tierBResult);
        Assert.Equal("Active", tierAResult);
    }

    [Fact]
    public async Task RedisRateLimitPolicyEvaluator_Should_Enforce_Window_Limit_And_FailOpen_On_Outage()
    {
        await using var pod = BuildPodServices(fixture.ConnectionString);
        var evaluator = pod.GetRequiredService<IRateLimitPolicyEvaluator>();
        var partition = $"ip:{Guid.CreateVersion7():N}";

        for (var i = 0; i < 3; i++)
        {
            var allowed = await evaluator.EvaluateAsync("auth-login", partition, 3, TimeSpan.FromSeconds(30), CancellationToken.None);
            Assert.True(allowed.Allowed);
        }

        var denied = await evaluator.EvaluateAsync("auth-login", partition, 3, TimeSpan.FromSeconds(30), CancellationToken.None);
        Assert.False(denied.Allowed);
        Assert.InRange(denied.RetryAfterSeconds, 1, 30);

        await using var offlinePod = BuildPodServices("127.0.0.1:1");
        var offlineEvaluator = offlinePod.GetRequiredService<IRateLimitPolicyEvaluator>();
        var failOpen = await offlineEvaluator.EvaluateAsync("auth-login", partition, 1, TimeSpan.FromSeconds(30), CancellationToken.None);
        Assert.True(failOpen.Allowed);
    }

    private static ServiceProvider BuildPodServices(string redisConnectionString)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Redis:ConnectionString"] = redisConnectionString,
                ["Redis:InstanceName"] = "smk:",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddPlatformCaching(config);
        return services.BuildServiceProvider();
    }
}
