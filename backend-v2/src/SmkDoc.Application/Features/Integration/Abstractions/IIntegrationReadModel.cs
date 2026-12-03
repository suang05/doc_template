using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Features.Integration.Abstractions;

public interface IIntegrationReadModel
{
    Task<PagedResult<DataConnectionDto>> ListConnectionsAsync(int page, int pageSize, string? search, CancellationToken ct);

    Task<DataConnectionDto?> GetConnectionByIdAsync(Guid connectionId, CancellationToken ct);

    Task<PagedResult<DatasetDto>> ListDatasetsAsync(int page, int pageSize, string? search, CancellationToken ct);

    Task<DatasetDto?> GetDatasetByIdAsync(Guid datasetId, CancellationToken ct);
}
