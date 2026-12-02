using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Tenancy.Abstractions;

namespace SmkDoc.Application.Features.Tenancy.ListAuditLogs;

public sealed record ListTenantAuditLogsQuery(string? Cursor, int Limit)
    : IRequest<CursorPagedResult<AuditLogDto>>;
