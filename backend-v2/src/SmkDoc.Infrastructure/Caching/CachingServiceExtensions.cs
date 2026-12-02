using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Infrastructure.Configuration;
using SmkDoc.Infrastructure.Persistence;
using StackExchange.Redis;
using ZiggyCreatures.Caching.Fusion;
using ZiggyCreatures.Caching.Fusion.Backplane;
using ZiggyCreatures.Caching.Fusion.Backplane.StackExchangeRedis;
using ZiggyCreatures.Caching.Fusion.Serialization.SystemTextJson;

namespace SmkDoc.Infrastructure.Caching;

[ExcludeFromCodeCoverage]
public static class CachingServiceExtensions
{
    public static IServiceCollection AddPlatformCaching(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var redisSection = configuration.GetSection(RedisOptions.SectionName);
        var connectionString = redisSection[nameof(RedisOptions.ConnectionString)];
        var instanceName = redisSection[nameof(RedisOptions.InstanceName)] ?? "smk:";

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddDistributedMemoryCache();
            services.AddFusionCache()
                .WithOptions(ConfigureFusionOptions)
                .WithDefaultEntryOptions(ConfigureDefaultEntryOptions)
                .WithSerializer(new FusionCacheSystemTextJsonSerializer(PlatformJsonOptions.Default))
                .AsHybridCache();

            services.AddSingleton<IRateLimitPolicyEvaluator>(sp => new RedisRateLimitPolicyEvaluator(
                sp.GetRequiredService<IOptions<RedisOptions>>(),
                sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<ILogger<RedisRateLimitPolicyEvaluator>>(),
                multiplexer: null));
            return services;
        }

        var redisConfig = BuildRedisConfiguration(connectionString);
        services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redisConfig));

        services.AddSingleton<IDistributedCache>(sp =>
        {
            var multiplexer = sp.GetRequiredService<IConnectionMultiplexer>();
            return new RedisCache(new RedisCacheOptions
            {
                ConnectionMultiplexerFactory = () => Task.FromResult(multiplexer),
                InstanceName = instanceName,
            });
        });

        services.AddSingleton<IFusionCacheBackplane>(sp =>
        {
            var multiplexer = sp.GetRequiredService<IConnectionMultiplexer>();
            return new RedisBackplane(new RedisBackplaneOptions
            {
                ConnectionMultiplexerFactory = () => Task.FromResult(multiplexer),
            });
        });

        services.AddFusionCache()
            .WithOptions(options =>
            {
                ConfigureFusionOptions(options);
                options.BackplaneChannelPrefix = $"{instanceName.TrimEnd(':')}:backplane";
            })
            .WithDefaultEntryOptions(ConfigureDefaultEntryOptions)
            .WithSerializer(new FusionCacheSystemTextJsonSerializer(PlatformJsonOptions.Default))
            .WithRegisteredDistributedCache()
            .WithRegisteredBackplane()
            .AsHybridCache();

        services.AddSingleton<IRateLimitPolicyEvaluator>(sp => new RedisRateLimitPolicyEvaluator(
            sp.GetRequiredService<IOptions<RedisOptions>>(),
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<RedisRateLimitPolicyEvaluator>>(),
            sp.GetRequiredService<IConnectionMultiplexer>()));

        return services;
    }

    public static ConfigurationOptions BuildRedisConfiguration(string connectionString)
    {
        var config = ConfigurationOptions.Parse(connectionString);
        config.AbortOnConnectFail = false;
        config.ConnectTimeout = 1000;
        config.SyncTimeout = 500;
        config.AsyncTimeout = 500;
        return config;
    }

    private static void ConfigureFusionOptions(FusionCacheOptions options)
    {
        options.DistributedCacheCircuitBreakerDuration = TimeSpan.FromSeconds(5);
        options.BackplaneCircuitBreakerDuration = TimeSpan.FromSeconds(5);
    }

    private static void ConfigureDefaultEntryOptions(FusionCacheEntryOptions options)
    {
        options.Duration = TimeSpan.FromMinutes(5);
        options.DistributedCacheSoftTimeout = TimeSpan.FromMilliseconds(500);
        options.DistributedCacheHardTimeout = TimeSpan.FromMilliseconds(1500);
        options.AllowBackgroundDistributedCacheOperations = false;
        options.ReThrowDistributedCacheExceptions = false;
        options.ReThrowBackplaneExceptions = false;
    }
}
