using Microsoft.EntityFrameworkCore;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Tenancy.Abstractions;
using SmkDoc.Domain.Common;

namespace SmkDoc.Infrastructure.Persistence.ReadModels;

public sealed class TenantReadModel(AppDbContext dbContext)
    : ITenantReadModel, ITenantQuotaReader, ITenantWebhookReader, ITenantRetentionReader
{
    public async Task<TenantQuotaDto?> GetQuotaAsync(Guid tenantId, CancellationToken ct)
    {
        var id = (TenantId)tenantId;
        var entity = await dbContext.Tenants
            .AsNoTracking()
            .SingleOrDefaultAsync(t => t.Id == id, ct);

        return entity?.ToDto().Quota;
    }

    public async Task<TenantWebhookTarget?> GetWebhookTargetAsync(Guid tenantId, CancellationToken ct)
    {
        var id = (TenantId)tenantId;
        var entity = await dbContext.Tenants
            .AsNoTracking()
            .SingleOrDefaultAsync(t => t.Id == id, ct);

        if (entity?.WebhookConfig is null || string.IsNullOrWhiteSpace(entity.WebhookConfig.CallbackUrl))
        {
            return null;
        }

        return new TenantWebhookTarget
        {
            CallbackUrl = new Uri(entity.WebhookConfig.CallbackUrl, UriKind.Absolute),
            EncryptedHmacSecret = entity.WebhookConfig.EncryptedHmacSecret,
            AllowedEgressCidrs = entity.AllowedEgressCidrs,
        };
    }

    public async Task<IReadOnlyList<TenantRetentionPolicy>> ListActiveRetentionPoliciesAsync(CancellationToken ct)
    {
        var tenants = await dbContext.Tenants
            .AsNoTracking()
            .ToListAsync(ct);

        return [.. tenants.Select(t => new TenantRetentionPolicy(t.Id.Value, t.Quota.RetentionDays))];
    }

    public async Task<TenantDto?> GetByIdAsync(Guid tenantId, CancellationToken ct)
    {
        var id = (TenantId)tenantId;
        var entity = await dbContext.Tenants
            .AsNoTracking()
            .SingleOrDefaultAsync(t => t.Id == id, ct);

        return entity?.ToDto();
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
}
