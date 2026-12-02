using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Tenancy.Abstractions;

namespace SmkDoc.Application.Features.Tenancy.ListAuditLogs;

[ControlPlaneRequest]
public sealed record ListManagementAuditLogsQuery(Guid? TenantId, string? Cursor, int Limit)
    : IRequest<CursorPagedResult<AuditLogDto>>;
