using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Application.Features.Tenancy.Abstractions;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed class RenderingPolicy(
    ITenantContext tenantContext,
    IPublishedTemplateReader templateReader,
    ITenantQuotaReader quotaReader,
    IIdempotencyScope idempotencyScope,
    TimeProvider timeProvider) : IRenderingPolicy
{
    public TenantId CurrentTenantId => tenantContext.GetRequiredTenantId();

    public string CallerIdentity => tenantContext.CallerIdentity;

    public DateTimeOffset UtcNow => timeProvider.GetUtcNow();

    public async Task<PublishedTemplateManifest> ResolveActiveTemplateAsync(
        string slug,
        int? explicitVersion,
        CancellationToken ct)
    {
        var tenantId = CurrentTenantId.Value;
        var manifest = await templateReader.GetPublishedBySlugAsync(tenantId, slug, explicitVersion, ct)
            ?? throw new ResourceNotFoundException($"Published template '{slug}' was not found.");

        if (!manifest.IsActive)
        {
            throw new BusinessRuleViolationException($"Template '{slug}' is inactive.", ErrorCodes.TemplateInactive);
        }

        return manifest;
    }

    public async Task<PublishedTemplateManifest> ResolveTemplateVersionByIdAsync(
        Guid templateId,
        int versionNumber,
        CancellationToken ct)
    {
        var tenantId = CurrentTenantId.Value;
        var manifest = await templateReader.GetVersionByIdAsync(tenantId, templateId, versionNumber, ct)
            ?? throw new ResourceNotFoundException($"Template '{templateId}' version {versionNumber} was not found.");

        if (!manifest.IsActive)
        {
            throw new BusinessRuleViolationException($"Template '{manifest.Slug}' is inactive.", ErrorCodes.TemplateInactive);
        }

        return manifest;
    }

    public async Task EnsureMonthlyQuotaAsync(int currentMonthCount, CancellationToken ct)
    {
        var quota = await quotaReader.GetQuotaAsync(CurrentTenantId.Value, ct);
        if (quota is not null && currentMonthCount >= quota.MaxDocumentsPerMonth)
        {
            throw new ForbiddenException(
                $"Tenant monthly document quota ({quota.MaxDocumentsPerMonth}) has been reached.",
                ErrorCodes.QuotaExceeded);
        }
    }

    public async Task EnsureBatchQuotaAsync(int itemCount, CancellationToken ct)
    {
        var quota = await quotaReader.GetQuotaAsync(CurrentTenantId.Value, ct);
        if (quota is not null && itemCount > quota.MaxBatchItems)
        {
            throw new ForbiddenException(
                $"Batch size ({itemCount}) exceeds tenant maximum ({quota.MaxBatchItems}).",
                ErrorCodes.QuotaExceeded);
        }
    }

    public void SetIdempotencyResponse<T>(T response) => idempotencyScope.SetResponse(response);
}
