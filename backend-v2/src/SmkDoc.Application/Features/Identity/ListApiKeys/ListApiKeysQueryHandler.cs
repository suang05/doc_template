using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Identity.Abstractions;

namespace SmkDoc.Application.Features.Identity.ListApiKeys;

public sealed class ListApiKeysQueryHandler(IIdentityReadModel readModel)
    : IRequestHandler<ListApiKeysQuery, PagedResult<ApiKeySummaryDto>>
{
    public Task<PagedResult<ApiKeySummaryDto>> Handle(ListApiKeysQuery request, CancellationToken cancellationToken) =>
        readModel.ListApiKeysAsync(request.Page, request.PageSize, cancellationToken);
}
