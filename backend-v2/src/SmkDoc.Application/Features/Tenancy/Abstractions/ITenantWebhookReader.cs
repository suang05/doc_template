namespace SmkDoc.Application.Features.Tenancy.Abstractions;

public interface ITenantWebhookReader
{
    Task<TenantWebhookTarget?> GetWebhookTargetAsync(Guid tenantId, CancellationToken ct);
}
