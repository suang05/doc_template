using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Domain.Common;

namespace SmkDoc.Infrastructure.Persistence.Interceptors;

public sealed class TenantWriteEnforcementInterceptor(ITenantContext tenantContext) : SaveChangesInterceptor
{
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not null)
        {
            EnforceTenantOwnership(eventData.Context);
        }

        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        if (eventData.Context is not null)
        {
            EnforceTenantOwnership(eventData.Context);
        }

        return result;
    }

    private void EnforceTenantOwnership(DbContext context)
    {
        var mutatedTenantEntities = context.ChangeTracker
            .Entries<IMustHaveTenant>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToList();

        if (mutatedTenantEntities.Count == 0)
        {
            return;
        }

        var currentTenantId = tenantContext.GetRequiredTenantId();
        foreach (var entry in mutatedTenantEntities)
        {
            if (entry.Entity.TenantId != currentTenantId)
            {
                throw ForbiddenException.Denied("Cross-tenant write operation is forbidden.");
            }
        }
    }
}
