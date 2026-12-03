namespace SmkDoc.Application.Features.Integration.Abstractions;

public interface IDatasetExecutionPort
{
    Task<DatasetExecutionResult> ExecuteAsync(DatasetExecutionRequest request, CancellationToken ct);
}
