using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Infrastructure.Persistence.Entities;

namespace SmkDoc.Infrastructure.Persistence.Interceptors;

public sealed class IdempotencySaveChangesInterceptor(
    IIdempotencyScope idempotencyScope,
    ITenantContext tenantContext) : SaveChangesInterceptor
{
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not null)
        {
            ApplyCompletionUpdate(eventData.Context);
        }

        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        if (eventData.Context is not null)
        {
            ApplyCompletionUpdate(eventData.Context);
        }

        return result;
    }

    private void ApplyCompletionUpdate(DbContext context)
    {
        if (idempotencyScope.ActiveRecordId is not { } recordId
            || idempotencyScope.SerializedResponseJson is not { } responseJson)
        {
            return;
        }

        var tracked = context.ChangeTracker
            .Entries<IdempotencyRecord>()
            .FirstOrDefault(e => e.Entity.Id == recordId);

        if (tracked is not null)
        {
            tracked.Entity.MarkCompleted(responseJson);
            return;
        }

        var stub = IdempotencyRecord.CreateCompletionStub(recordId, tenantContext.GetRequiredTenantId());
        var entry = context.Set<IdempotencyRecord>().Attach(stub);
        stub.MarkCompleted(responseJson);
        entry.Property(x => x.Status).IsModified = true;
        entry.Property(x => x.ResponseJson).IsModified = true;
    }
}
