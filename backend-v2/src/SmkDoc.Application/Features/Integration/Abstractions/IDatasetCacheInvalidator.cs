namespace SmkDoc.Application.Features.Integration.Abstractions;

public interface IDatasetCacheInvalidator
{
    Task InvalidateDatasetAsync(Guid tenantId, Guid datasetId, CancellationToken ct);
}
