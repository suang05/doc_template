namespace SmkDoc.Application.Features.Identity.Abstractions;

public interface IUserMembershipReader
{
    Task<IReadOnlyList<UserTenantMembershipDto>> ListUserTenantsAsync(Guid userId, bool isSuperAdmin, CancellationToken ct);

    Task<string?> GetUserTenantRoleAsync(Guid userId, Guid tenantId, CancellationToken ct);
}
