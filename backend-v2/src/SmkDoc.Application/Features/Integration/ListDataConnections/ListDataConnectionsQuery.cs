using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Integration.Abstractions;

namespace SmkDoc.Application.Features.Integration.ListDataConnections;

public sealed record ListDataConnectionsQuery(int Page, int PageSize, string? Search)
    : IRequest<PagedResult<DataConnectionDto>>;

public sealed class ListDataConnectionsQueryHandler(IIntegrationReadModel readModel)
    : IRequestHandler<ListDataConnectionsQuery, PagedResult<DataConnectionDto>>
{
    public Task<PagedResult<DataConnectionDto>> Handle(
        ListDataConnectionsQuery request,
        CancellationToken cancellationToken) =>
        readModel.ListConnectionsAsync(request.Page, request.PageSize, request.Search, cancellationToken);
}
