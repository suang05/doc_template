namespace SmkDoc.Application.Features.Tenancy.Abstractions;

public interface ITenantStatusReader
{
    Task<string?> GetStatusAsync(Guid tenantId, CancellationToken ct);

    Task InvalidateAsync(Guid tenantId, CancellationToken ct);
}
