using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Domain.Common;
using SmkDoc.Infrastructure.Persistence.Entities;

namespace SmkDoc.Infrastructure.Persistence.Interceptors;

public sealed class OutboxSaveChangesInterceptor(
    ITenantContext tenantContext,
    TimeProvider timeProvider) : SaveChangesInterceptor
{
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not null)
        {
            HarvestDomainEvents(eventData.Context);
        }

        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        if (eventData.Context is not null)
        {
            HarvestDomainEvents(eventData.Context);
        }

        return result;
    }

    private void HarvestDomainEvents(DbContext context)
    {
        var eventHolders = context.ChangeTracker
            .Entries<IHaveDomainEvents>()
            .Select(e => e.Entity)
            .Where(e => e.DomainEvents.Count > 0)
            .ToList();

        if (eventHolders.Count == 0)
        {
            return;
        }

        var traceId = Activity.Current?.Id;
        var fallbackTenantId = tenantContext.TryGetTenantId()?.Value;
        var outboxSet = context.Set<OutboxMessage>();

        foreach (var holder in eventHolders)
        {
            var tenantId = (holder as IMustHaveTenant)?.TenantId.Value ?? fallbackTenantId;
            foreach (var domainEvent in holder.DomainEvents)
            {
                var payloadJson = JsonSerializer.Serialize(domainEvent, domainEvent.GetType(), PlatformJsonOptions.Default);
                var message = OutboxMessage.Create(
                    tenantId,
                    domainEvent.GetType().Name,
                    payloadJson,
                    traceId,
                    domainEvent.OccurredAt == default ? timeProvider.GetUtcNow() : domainEvent.OccurredAt);
                outboxSet.Add(message);
            }

            holder.ClearDomainEvents();
        }
    }
}
