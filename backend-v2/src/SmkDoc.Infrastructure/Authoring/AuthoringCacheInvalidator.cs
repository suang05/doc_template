using Microsoft.Extensions.Caching.Hybrid;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Infrastructure.Caching;

namespace SmkDoc.Infrastructure.Authoring;

public sealed class AuthoringCacheInvalidator(HybridCache hybridCache) : IAuthoringCacheInvalidator
{
    public Task InvalidateTemplateAsync(Guid tenantId, string slug, CancellationToken ct) =>
        hybridCache.RemoveAsync(CacheKeys.PublishedTemplate(tenantId, slug), ct).AsTask();

    public Task InvalidateFontCatalogAsync(Guid tenantId, CancellationToken ct) =>
        hybridCache.RemoveAsync(CacheKeys.FontCatalog(tenantId), ct).AsTask();
}
