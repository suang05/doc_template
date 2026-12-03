using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Integration.Abstractions;

namespace SmkDoc.Application.Features.Integration.ListDatasets;

public sealed record ListDatasetsQuery(int Page, int PageSize, string? Search)
    : IRequest<PagedResult<DatasetDto>>;

public sealed class ListDatasetsQueryHandler(IIntegrationReadModel readModel)
    : IRequestHandler<ListDatasetsQuery, PagedResult<DatasetDto>>
{
    public Task<PagedResult<DatasetDto>> Handle(ListDatasetsQuery request, CancellationToken cancellationToken) =>
        readModel.ListDatasetsAsync(request.Page, request.PageSize, request.Search, cancellationToken);
}
