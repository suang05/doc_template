using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Rendering.Abstractions;

namespace SmkDoc.Application.Features.Rendering.ListGenerationLogs;

public sealed class ListGenerationLogsQueryHandler(IGenerationLogReadModel readModel)
    : IRequestHandler<ListGenerationLogsQuery, CursorPagedResult<GenerationLogSummaryDto>>
{
    public Task<CursorPagedResult<GenerationLogSummaryDto>> Handle(
        ListGenerationLogsQuery request,
        CancellationToken cancellationToken) =>
        readModel.ListAsync(request.Cursor, request.Limit, request.TemplateSlug, request.Status, cancellationToken);
}
