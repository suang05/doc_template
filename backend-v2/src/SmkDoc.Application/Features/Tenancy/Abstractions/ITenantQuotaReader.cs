namespace SmkDoc.Application.Features.Tenancy.Abstractions;

public interface ITenantQuotaReader
{
    Task<TenantQuotaDto?> GetQuotaAsync(Guid tenantId, CancellationToken ct);
}
