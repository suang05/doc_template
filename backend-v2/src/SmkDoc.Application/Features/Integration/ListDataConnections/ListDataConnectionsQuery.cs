using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Integration.Abstractions;

namespace SmkDoc.Application.Features.Integration.ListDataConnections;

public sealed record ListDataConnectionsQuery(int Page, int PageSize, string? Search)
    : IRequest<PagedResult<DataConnectionDto>>;
