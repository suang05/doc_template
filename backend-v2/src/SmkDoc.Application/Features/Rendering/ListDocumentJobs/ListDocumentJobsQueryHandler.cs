using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Rendering.Abstractions;

namespace SmkDoc.Application.Features.Rendering.ListDocumentJobs;

public sealed class ListDocumentJobsQueryHandler(IDocumentJobReadModel readModel)
    : IRequestHandler<ListDocumentJobsQuery, CursorPagedResult<DocumentJobSummaryDto>>
{
    public Task<CursorPagedResult<DocumentJobSummaryDto>> Handle(
        ListDocumentJobsQuery request,
        CancellationToken cancellationToken) =>
        readModel.ListAsync(request.Cursor, request.Limit, request.Status, cancellationToken);
}
