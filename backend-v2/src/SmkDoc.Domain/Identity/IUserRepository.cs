using SmkDoc.Domain.Common;

namespace SmkDoc.Domain.Identity;

public interface IUserRepository
{
    Task<User?> FindByIdAsync(UserId id, CancellationToken ct);

    Task<User?> FindByEmailAsync(EmailAddress email, CancellationToken ct);

    Task<User?> FindByIdWithTenantMembershipAsync(UserId id, TenantId tenantId, CancellationToken ct);

    Task<bool> ExistsByEmailAsync(EmailAddress email, CancellationToken ct);

    void Add(User user);
}
