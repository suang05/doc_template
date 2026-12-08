namespace SmkDoc.Application.Common.Interfaces;

public interface IRetentionPurgeStore
{
    Task<int> PurgeGlobalOutboxAsync(CancellationToken ct);

    Task<int> PurgeTenantExpiredRecordsAsync(Guid tenantId, int retentionDays, DateTimeOffset now, CancellationToken ct);
}
