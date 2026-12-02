using Dapper;
using Microsoft.Extensions.Caching.Hybrid;
using Npgsql;
using SmkDoc.Application.Features.Identity.Abstractions;
using SmkDoc.Infrastructure.Caching;

namespace SmkDoc.Infrastructure.Persistence.Auth;

public sealed class PostgresApiKeyAuthenticator(
    HybridCache hybridCache,
    NpgsqlDataSource dataSource) : IApiKeyAuthenticator
{
    private const string ResolveSql =
        """
        SELECT
            id AS Id,
            tenant_id AS TenantId,
            secret_hmac_hash AS SecretHmacHash,
            scope AS Scope,
            expires_at AS ExpiresAt,
            revoked_at AS RevokedAt
        FROM public.fn_resolve_api_key_by_prefix(@KeyPrefix);
        """;

    public async Task<ResolvedApiKeyRecord?> ResolveByPrefixAsync(string keyPrefix, CancellationToken ct)
    {
        var cacheKey = CacheKeys.AuthKey(keyPrefix);
        var wrapper = await hybridCache.GetOrCreateAsync(
            cacheKey,
            async token =>
            {
                await using var conn = await dataSource.OpenConnectionAsync(token);
                var row = await conn.QuerySingleOrDefaultAsync<ResolvedApiKeyRecord>(
                    new CommandDefinition(ResolveSql, new { KeyPrefix = keyPrefix }, cancellationToken: token));
                return new CachedApiKeyEnvelope(row);
            },
            CacheEntryProfiles.TierASecurity,
            cancellationToken: ct);

        return wrapper.Record;
    }

    public Task InvalidatePrefixAsync(string keyPrefix, CancellationToken ct) =>
        hybridCache.RemoveAsync(CacheKeys.AuthKey(keyPrefix), ct).AsTask();

    private sealed record CachedApiKeyEnvelope(ResolvedApiKeyRecord? Record);
}
