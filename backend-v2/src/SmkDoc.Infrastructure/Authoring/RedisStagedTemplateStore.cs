using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Infrastructure.Caching;
using SmkDoc.Infrastructure.Persistence;
using StackExchange.Redis;

namespace SmkDoc.Infrastructure.Authoring;

public sealed class RedisStagedTemplateStore(
    IDistributedCache distributedCache,
    TimeProvider timeProvider) : IStagedTemplateStore
{
    private static readonly DistributedCacheEntryOptions SlidingOptions = new()
    {
        SlidingExpiration = TimeSpan.FromMinutes(30),
    };

    public DateTimeOffset UtcNow => timeProvider.GetUtcNow();

    public async Task SaveAsync(StagedTemplateRecord record, CancellationToken ct)
    {
        var key = CacheKeys.StagedTemplate(record.TenantId, record.StagedId);
        var json = JsonSerializer.Serialize(record, PlatformJsonOptions.Default);

        try
        {
            await distributedCache.SetStringAsync(key, json, SlidingOptions, ct);
        }
        catch (RedisException ex)
        {
            throw new ExternalServiceException("Staged template session store (Redis) is unavailable.", ex);
        }
        catch (TimeoutException ex)
        {
            throw new ExternalServiceException("Staged template session store (Redis) timed out.", ex);
        }
    }

    public async Task<StagedTemplateRecord?> GetAsync(Guid tenantId, Guid stagedId, CancellationToken ct)
    {
        var key = CacheKeys.StagedTemplate(tenantId, stagedId);
        try
        {
            var json = await distributedCache.GetStringAsync(key, ct);
            return string.IsNullOrWhiteSpace(json)
                ? null
                : JsonSerializer.Deserialize<StagedTemplateRecord>(json, PlatformJsonOptions.Default);
        }
        catch (RedisException ex)
        {
            throw new ExternalServiceException("Staged template session store (Redis) is unavailable.", ex);
        }
        catch (TimeoutException ex)
        {
            throw new ExternalServiceException("Staged template session store (Redis) timed out.", ex);
        }
    }

    public async Task DeleteAsync(Guid tenantId, Guid stagedId, CancellationToken ct)
    {
        var key = CacheKeys.StagedTemplate(tenantId, stagedId);
        try
        {
            await distributedCache.RemoveAsync(key, ct);
        }
        catch (RedisException ex)
        {
            throw new ExternalServiceException("Staged template session store (Redis) is unavailable.", ex);
        }
        catch (TimeoutException ex)
        {
            throw new ExternalServiceException("Staged template session store (Redis) timed out.", ex);
        }
    }
}
