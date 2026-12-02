using Dapper;
using Microsoft.Extensions.Caching.Hybrid;
using Npgsql;
using SmkDoc.Application.Features.Identity.Abstractions;
using SmkDoc.Infrastructure.Caching;

namespace SmkDoc.Infrastructure.Security;

public sealed class CachedUserStatusReader(
    HybridCache hybridCache,
    NpgsqlDataSource dataSource) : IUserStatusReader
{
    private const string QuerySql =
        """
        SELECT
            is_active AS IsActive,
            system_role AS SystemRole
        FROM users
        WHERE id = @UserId
        LIMIT 1;
        """;

    public async Task<UserStatusRecord?> GetStatusAsync(Guid userId, CancellationToken ct)
    {
        var key = CacheKeys.UserStatus(userId);
        var envelope = await hybridCache.GetOrCreateAsync(
            key,
            async token =>
            {
                await using var conn = await dataSource.OpenConnectionAsync(token);
                var record = await conn.QuerySingleOrDefaultAsync<UserStatusRecord>(
                    new CommandDefinition(QuerySql, new { UserId = userId }, cancellationToken: token));
                return new CachedUserStatusEnvelope(record);
            },
            CacheEntryProfiles.TierASecurity,
            cancellationToken: ct);

        return envelope.Record;
    }

    public Task InvalidateAsync(Guid userId, CancellationToken ct) =>
        hybridCache.RemoveAsync(CacheKeys.UserStatus(userId), ct).AsTask();

    private sealed record CachedUserStatusEnvelope(UserStatusRecord? Record);
}
