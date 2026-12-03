using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.ListTemplates;

public sealed record ListTemplatesQuery(
    int Page,
    int PageSize,
    string? Search,
    string? Category,
    string? Sort) : IRequest<PagedResult<TemplateSummaryDto>>;

public sealed class ListTemplatesQueryHandler(ITemplateReadModel readModel)
    : IRequestHandler<ListTemplatesQuery, PagedResult<TemplateSummaryDto>>
{
    public Task<PagedResult<TemplateSummaryDto>> Handle(ListTemplatesQuery request, CancellationToken cancellationToken) =>
        readModel.ListAsync(
            new TemplateListFilter(request.Page, request.PageSize, request.Search, request.Category, request.Sort),
            cancellationToken);
}
