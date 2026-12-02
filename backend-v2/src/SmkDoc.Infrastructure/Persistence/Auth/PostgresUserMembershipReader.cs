using Dapper;
using Npgsql;
using SmkDoc.Application.Features.Identity.Abstractions;

namespace SmkDoc.Infrastructure.Persistence.Auth;

public sealed class PostgresUserMembershipReader(NpgsqlDataSource dataSource) : IUserMembershipReader
{
    private const string SuperAdminTenantsSql =
        """
        SELECT
            t.id AS TenantId,
            t.slug AS TenantSlug,
            t.name AS TenantName,
            t.status AS TenantStatus,
            'SuperAdmin' AS TenantRole
        FROM tenants t
        ORDER BY t.name ASC, t.id ASC;
        """;

    private const string MemberTenantsSql =
        """
        SELECT
            t.id AS TenantId,
            t.slug AS TenantSlug,
            t.name AS TenantName,
            t.status AS TenantStatus,
            m.tenant_role AS TenantRole
        FROM public.fn_list_user_memberships(@UserId) m
        INNER JOIN tenants t ON t.id = m.tenant_id
        ORDER BY t.name ASC, t.id ASC;
        """;

    private const string UserTenantRoleSql =
        """
        SELECT m.tenant_role
        FROM public.fn_list_user_memberships(@UserId) m
        WHERE m.tenant_id = @TenantId
        LIMIT 1;
        """;

    public async Task<IReadOnlyList<UserTenantMembershipDto>> ListUserTenantsAsync(
        Guid userId,
        bool isSuperAdmin,
        CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        var sql = isSuperAdmin ? SuperAdminTenantsSql : MemberTenantsSql;
        var rows = await conn.QueryAsync<UserTenantMembershipDto>(
            new CommandDefinition(sql, new { UserId = userId }, cancellationToken: ct));

        return [.. rows];
    }

    public async Task<string?> GetUserTenantRoleAsync(Guid userId, Guid tenantId, CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        return await conn.ExecuteScalarAsync<string?>(
            new CommandDefinition(UserTenantRoleSql, new { UserId = userId, TenantId = tenantId }, cancellationToken: ct));
    }
}
