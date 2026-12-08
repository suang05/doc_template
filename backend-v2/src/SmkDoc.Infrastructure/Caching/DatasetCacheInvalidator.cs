using Microsoft.Extensions.Caching.Hybrid;
using SmkDoc.Application.Features.Integration.Abstractions;

namespace SmkDoc.Infrastructure.Caching;

public sealed class DatasetCacheInvalidator(HybridCache hybridCache) : IDatasetCacheInvalidator
{
    public Task InvalidateDatasetAsync(Guid tenantId, Guid datasetId, CancellationToken ct) =>
        hybridCache.RemoveByTagAsync(CacheKeys.DatasetTag(tenantId, datasetId), ct).AsTask();
}
