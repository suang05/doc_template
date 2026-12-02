using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Features.Tenancy.Abstractions;

public interface IAuditLogReadModel
{
    Task<CursorPagedResult<AuditLogDto>> ListCursorAsync(
        Guid? filterTenantId,
        string? cursor,
        int limit,
        CancellationToken ct);
}
