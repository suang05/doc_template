using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Tenancy.Abstractions;

namespace SmkDoc.Application.Features.Tenancy.ListAuditLogs;

public sealed class ListManagementAuditLogsQueryHandler(IAuditLogReadModel readModel)
    : IRequestHandler<ListManagementAuditLogsQuery, CursorPagedResult<AuditLogDto>>
{
    public Task<CursorPagedResult<AuditLogDto>> Handle(
        ListManagementAuditLogsQuery request,
        CancellationToken cancellationToken) =>
        readModel.ListCursorAsync(request.TenantId, request.Cursor, request.Limit, cancellationToken);
}
