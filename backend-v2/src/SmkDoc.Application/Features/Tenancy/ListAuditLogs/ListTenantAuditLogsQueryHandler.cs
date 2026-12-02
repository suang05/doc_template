using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Tenancy.Abstractions;

namespace SmkDoc.Application.Features.Tenancy.ListAuditLogs;

public sealed class ListTenantAuditLogsQueryHandler(
    ITenantContext tenantContext,
    IAuditLogReadModel readModel) : IRequestHandler<ListTenantAuditLogsQuery, CursorPagedResult<AuditLogDto>>
{
    public Task<CursorPagedResult<AuditLogDto>> Handle(
        ListTenantAuditLogsQuery request,
        CancellationToken cancellationToken) =>
        readModel.ListCursorAsync(tenantContext.GetRequiredTenantId().Value, request.Cursor, request.Limit, cancellationToken);
}
