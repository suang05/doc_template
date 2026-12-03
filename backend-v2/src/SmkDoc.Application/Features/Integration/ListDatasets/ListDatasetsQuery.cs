using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Integration.Abstractions;

namespace SmkDoc.Application.Features.Integration.ListDatasets;

public sealed record ListDatasetsQuery(int Page, int PageSize, string? Search)
    : IRequest<PagedResult<DatasetDto>>;
