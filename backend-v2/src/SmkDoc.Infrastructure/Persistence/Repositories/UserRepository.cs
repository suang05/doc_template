using System.Data;
using Microsoft.EntityFrameworkCore;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Identity;

namespace SmkDoc.Infrastructure.Persistence.Repositories;

public sealed class UserRepository(AppDbContext dbContext) : IUserRepository
{
    public Task<User?> FindByIdAsync(UserId id, CancellationToken ct) =>
        dbContext.Users.SingleOrDefaultAsync(u => u.Id == id, ct);

    public Task<User?> FindByEmailAsync(EmailAddress email, CancellationToken ct) =>
        dbContext.Users.SingleOrDefaultAsync(u => u.Email == email, ct);

    public async Task<User?> FindByIdWithTenantMembershipAsync(UserId id, TenantId tenantId, CancellationToken ct)
    {
        var ownedTx = dbContext.Database.CurrentTransaction is null
            ? await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct)
            : null;
        try
        {
            var user = await dbContext.Users
                .Include(u => u.Memberships.Where(m => m.TenantId == tenantId))
                .SingleOrDefaultAsync(u => u.Id == id, ct);

            if (ownedTx is not null)
            {
                await ownedTx.CommitAsync(ct);
            }

            return user;
        }
        finally
        {
            if (ownedTx is not null)
            {
                await ownedTx.DisposeAsync();
            }
        }
    }

    public Task<bool> ExistsByEmailAsync(EmailAddress email, CancellationToken ct) =>
        dbContext.Users.AnyAsync(u => u.Email == email, ct);

    public void Add(User user) => dbContext.Users.Add(user);
}
