using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.ListFonts;

public sealed record ListFontsQuery(int Page, int PageSize, string? Search) : IRequest<PagedResult<FontDto>>;

public sealed class ListFontsQueryHandler(IFontReadModel readModel)
    : IRequestHandler<ListFontsQuery, PagedResult<FontDto>>
{
    public Task<PagedResult<FontDto>> Handle(ListFontsQuery request, CancellationToken cancellationToken) =>
        readModel.ListAsync(request.Page, request.PageSize, request.Search, cancellationToken);
}
