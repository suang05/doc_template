using Dapper;
using Microsoft.Extensions.Caching.Hybrid;
using Npgsql;
using SmkDoc.Application.Features.Tenancy.Abstractions;
using SmkDoc.Infrastructure.Caching;

namespace SmkDoc.Infrastructure.Security;

public sealed class CachedTenantStatusReader(
    HybridCache hybridCache,
    NpgsqlDataSource dataSource) : ITenantStatusReader
{
    private const string QuerySql = "SELECT status FROM tenants WHERE id = @TenantId LIMIT 1;";

    public async Task<string?> GetStatusAsync(Guid tenantId, CancellationToken ct)
    {
        var key = CacheKeys.TenantStatus(tenantId);
        var cached = await hybridCache.GetOrCreateAsync(
            key,
            async token =>
            {
                await using var conn = await dataSource.OpenConnectionAsync(token);
                var status = await conn.ExecuteScalarAsync<string?>(
                    new CommandDefinition(QuerySql, new { TenantId = tenantId }, cancellationToken: token));
                return status ?? string.Empty;
            },
            CacheEntryProfiles.TierASecurity,
            cancellationToken: ct);

        return string.IsNullOrEmpty(cached) ? null : cached;
    }

    public Task InvalidateAsync(Guid tenantId, CancellationToken ct) =>
        hybridCache.RemoveAsync(CacheKeys.TenantStatus(tenantId), ct).AsTask();
}
