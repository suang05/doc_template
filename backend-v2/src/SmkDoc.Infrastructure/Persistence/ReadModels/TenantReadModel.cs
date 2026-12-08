using Microsoft.EntityFrameworkCore;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Tenancy.Abstractions;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Tenancy;

namespace SmkDoc.Infrastructure.Persistence.ReadModels;

public sealed class TenantReadModel(AppDbContext dbContext)
    : ITenantReadModel, ITenantQuotaReader, ITenantWebhookReader, ITenantRetentionReader
{
    public async Task<TenantQuotaDto?> GetQuotaAsync(Guid tenantId, CancellationToken ct)
    {
        var id = (TenantId)tenantId;
        var quota = await dbContext.Tenants
            .AsNoTracking()
            .Where(t => t.Id == id)
            .Select(t => t.Quota)
            .SingleOrDefaultAsync(ct);

        return quota is null ? null : MapQuota(quota);
    }

    public async Task<TenantWebhookTarget?> GetWebhookTargetAsync(Guid tenantId, CancellationToken ct)
    {
        var id = (TenantId)tenantId;
        var row = await dbContext.Tenants
            .AsNoTracking()
            .Where(t => t.Id == id && t.Status == TenantStatus.Active)
            .Select(t => new { t.WebhookConfig, t.AllowedEgressCidrs })
            .SingleOrDefaultAsync(ct);

        if (row?.WebhookConfig is not { IsEnabled: true } config
            || string.IsNullOrWhiteSpace(config.CallbackUrl))
        {
            return null;
        }

        return new TenantWebhookTarget
        {
            CallbackUrl = new Uri(config.CallbackUrl, UriKind.Absolute),
            EncryptedHmacSecret = config.EncryptedHmacSecret,
            AllowedEgressCidrs = row.AllowedEgressCidrs,
        };
    }

    public async Task<IReadOnlyList<TenantRetentionPolicy>> ListActiveRetentionPoliciesAsync(CancellationToken ct)
    {
        var rows = await dbContext.Tenants
            .AsNoTracking()
            .Where(t => t.Status == TenantStatus.Active)
            .Select(t => new { Id = t.Id.Value, t.Quota.RetentionDays })
            .ToListAsync(ct);

        return [.. rows.Select(r => new TenantRetentionPolicy(r.Id, r.RetentionDays))];
    }

    public async Task<TenantDto?> GetByIdAsync(Guid tenantId, CancellationToken ct)
    {
        var id = (TenantId)tenantId;
        var row = await dbContext.Tenants
            .AsNoTracking()
            .Where(t => t.Id == id)
            .Select(t => new
            {
                Id = t.Id.Value,
                Slug = t.Slug.Value,
                t.Name,
                t.Status,
                t.Quota,
                t.WebhookConfig,
                t.AllowedEgressCidrs,
                t.Version,
                t.CreatedAt,
                t.UpdatedAt,
            })
            .SingleOrDefaultAsync(ct);

        if (row is null)
        {
            return null;
        }

        return new TenantDto
        {
            Id = row.Id,
            Slug = row.Slug,
            Name = row.Name,
            Status = row.Status.ToString(),
            Quota = MapQuota(row.Quota),
            WebhookConfig = row.WebhookConfig is null
                ? null
                : new WebhookConfigDto
                {
                    CallbackUrl = row.WebhookConfig.CallbackUrl,
                    IsEnabled = row.WebhookConfig.IsEnabled,
                    HasSecretConfigured = !string.IsNullOrWhiteSpace(row.WebhookConfig.EncryptedHmacSecret),
                },
            AllowedEgressCidrs = row.AllowedEgressCidrs,
            Version = row.Version,
            CreatedAt = row.CreatedAt,
            UpdatedAt = row.UpdatedAt,
        };
    }

    public async Task<PagedResult<TenantSummaryDto>> ListAsync(
        int page,
        int pageSize,
        string? search,
        string? sort,
        CancellationToken ct)
    {
        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 100);

        var query = dbContext.Tenants.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(t => EF.Functions.ILike(t.Name, $"%{term}%"));
        }

        var totalCount = await query.CountAsync(ct);
        var ordered = sort switch
        {
            "name" => query.OrderBy(t => t.Name).ThenBy(t => t.Id),
            "-name" => query.OrderByDescending(t => t.Name).ThenBy(t => t.Id),
            "createdAt" => query.OrderBy(t => t.CreatedAt).ThenBy(t => t.Id),
            _ => query.OrderByDescending(t => t.CreatedAt).ThenBy(t => t.Id),
        };

        var items = await ordered
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(t => new TenantSummaryDto
            {
                Id = t.Id.Value,
                Slug = t.Slug.Value,
                Name = t.Name,
                Status = t.Status.ToString(),
                Version = t.Version,
                CreatedAt = t.CreatedAt,
            })
            .ToListAsync(ct);

        return new PagedResult<TenantSummaryDto>(items, safePage, safeSize, totalCount);
    }

    private static TenantQuotaDto MapQuota(TenantQuota quota) =>
        new()
        {
            MaxTemplatesPerTenant = quota.MaxTemplatesPerTenant,
            MaxDocumentsPerMonth = quota.MaxDocumentsPerMonth,
            MaxBatchItems = quota.MaxBatchItems,
            MaxStorageMb = quota.MaxStorageMb,
            RetentionDays = quota.RetentionDays,
        };
}
