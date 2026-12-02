using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Features.Tenancy.Abstractions;

public interface ITenantReadModel
{
    Task<TenantDto?> GetByIdAsync(Guid tenantId, CancellationToken ct);

    Task<PagedResult<TenantSummaryDto>> ListAsync(int page, int pageSize, string? search, string? sort, CancellationToken ct);
}
