namespace SmkDoc.Application.Features.Integration.Abstractions;

public interface IDatasetExecutionPort
{
    Task<DatasetExecutionResult> ExecuteAsync(DatasetExecutionRequest request, CancellationToken ct);

    Task<DatasetExecutionResult> ExecuteByAliasAsync(
        Guid tenantId,
        string datasetAlias,
        IReadOnlyDictionary<string, object?> parameters,
        CancellationToken ct);

    Task<DatasetCacheDescriptor?> FindDescriptorByAliasAsync(
        Guid tenantId,
        string datasetAlias,
        CancellationToken ct);
}
