using Dapper;
using Npgsql;
using SmkDoc.Application.Features.Identity.Abstractions;

namespace SmkDoc.Infrastructure.Persistence.Auth;

public sealed class PostgresRefreshTokenStore(
    NpgsqlDataSource dataSource,
    TimeProvider timeProvider) : IRefreshTokenStore
{
    private const string InsertSql =
        """
        INSERT INTO refresh_tokens (id, user_id, family_id, token_hash, expires_at, created_at)
        VALUES (@Id, @UserId, @FamilyId, @TokenHash, @ExpiresAt, @CreatedAt);
        """;

    private const string FindSql =
        """
        SELECT
            id AS Id,
            user_id AS UserId,
            family_id AS FamilyId,
            expires_at AS ExpiresAt,
            revoked_at AS RevokedAt
        FROM refresh_tokens
        WHERE token_hash = @TokenHash
        LIMIT 1;
        """;

    private const string MarkReplacedSql =
        """
        UPDATE refresh_tokens
        SET revoked_at = @RevokedAt, replaced_by_id = @ReplacedById
        WHERE id = @TokenId AND revoked_at IS NULL;
        """;

    private const string RevokeFamilySql =
        """
        UPDATE refresh_tokens
        SET revoked_at = @RevokedAt
        WHERE family_id = @FamilyId AND revoked_at IS NULL;
        """;

    private const string RevokeAllForUserSql =
        """
        UPDATE refresh_tokens
        SET revoked_at = @RevokedAt
        WHERE user_id = @UserId AND revoked_at IS NULL;
        """;

    public async Task<Guid> CreateAsync(
        Guid userId,
        Guid familyId,
        string tokenHashHex,
        DateTimeOffset expiresAt,
        CancellationToken ct)
    {
        var id = Guid.CreateVersion7();
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(
            new CommandDefinition(
                InsertSql,
                new
                {
                    Id = id,
                    UserId = userId,
                    FamilyId = familyId,
                    TokenHash = tokenHashHex,
                    ExpiresAt = expiresAt,
                    CreatedAt = timeProvider.GetUtcNow(),
                },
                cancellationToken: ct));
        return id;
    }

    public async Task<RefreshTokenRecord?> FindByTokenHashAsync(string tokenHashHex, CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        return await conn.QuerySingleOrDefaultAsync<RefreshTokenRecord>(
            new CommandDefinition(FindSql, new { TokenHash = tokenHashHex }, cancellationToken: ct));
    }

    public async Task<bool> MarkReplacedAsync(Guid tokenId, Guid replacedById, DateTimeOffset revokedAt, CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        var affected = await conn.ExecuteAsync(
            new CommandDefinition(
                MarkReplacedSql,
                new { TokenId = tokenId, ReplacedById = replacedById, RevokedAt = revokedAt },
                cancellationToken: ct));
        return affected == 1;
    }

    public async Task RevokeFamilyAsync(Guid familyId, DateTimeOffset revokedAt, CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(
            new CommandDefinition(
                RevokeFamilySql,
                new { FamilyId = familyId, RevokedAt = revokedAt },
                cancellationToken: ct));
    }

    public async Task RevokeAllForUserAsync(Guid userId, DateTimeOffset revokedAt, CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await conn.ExecuteAsync(
            new CommandDefinition(
                RevokeAllForUserSql,
                new { UserId = userId, RevokedAt = revokedAt },
                cancellationToken: ct));
    }
}
