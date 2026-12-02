using SmkDoc.Domain.Tenancy;

namespace SmkDoc.Application.Features.Tenancy.Abstractions;

public static class TenantMappings
{
    public static TenantDto ToDto(this Tenant tenant) =>
        new()
        {
            Id = tenant.Id.Value,
            Slug = tenant.Slug.Value,
            Name = tenant.Name,
            Status = tenant.Status.ToString(),
            Quota = new TenantQuotaDto
            {
                MaxTemplatesPerTenant = tenant.Quota.MaxTemplatesPerTenant,
                MaxDocumentsPerMonth = tenant.Quota.MaxDocumentsPerMonth,
                MaxBatchItems = tenant.Quota.MaxBatchItems,
                MaxStorageMb = tenant.Quota.MaxStorageMb,
                RetentionDays = tenant.Quota.RetentionDays,
            },
            WebhookConfig = tenant.WebhookConfig is null
                ? null
                : new WebhookConfigDto
                {
                    CallbackUrl = tenant.WebhookConfig.CallbackUrl,
                    IsEnabled = tenant.WebhookConfig.IsEnabled,
                    HasSecretConfigured = !string.IsNullOrWhiteSpace(tenant.WebhookConfig.EncryptedHmacSecret),
                },
            AllowedEgressCidrs = tenant.AllowedEgressCidrs,
            Version = tenant.Version,
            CreatedAt = tenant.CreatedAt,
            UpdatedAt = tenant.UpdatedAt,
        };
}
