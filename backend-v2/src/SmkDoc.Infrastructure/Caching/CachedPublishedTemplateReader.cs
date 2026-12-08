using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Infrastructure.Persistence;
using SmkDoc.Infrastructure.Persistence.Repositories;

namespace SmkDoc.Infrastructure.Caching;

public sealed class CachedPublishedTemplateReader(
    AppDbContext dbContext,
    HybridCache hybridCache) : IPublishedTemplateReader
{
    private static readonly HybridCacheEntryOptions TierBOptions = new()
    {
        LocalCacheExpiration = TimeSpan.FromMinutes(2),
        Expiration = TimeSpan.FromMinutes(30),
    };

    public async Task<PublishedTemplateManifest?> GetPublishedBySlugAsync(
        Guid tenantId,
        string slug,
        int? explicitVersion,
        CancellationToken ct)
    {
        var normalizedSlug = slug.Trim().ToLowerInvariant();
        if (explicitVersion is { } targetVersion)
        {
            return await LoadFromDbBySlugAsync(normalizedSlug, targetVersion, ct);
        }

        var cacheKey = CacheKeys.PublishedTemplate(tenantId, normalizedSlug);
        return await hybridCache.GetOrCreateAsync(
            cacheKey,
            async token => await LoadFromDbBySlugAsync(normalizedSlug, explicitVersion: null, token),
            TierBOptions,
            cancellationToken: ct);
    }

    public async Task<PublishedTemplateManifest?> GetVersionByIdAsync(
        Guid tenantId,
        Guid templateId,
        int versionNumber,
        CancellationToken ct)
    {
        var id = (TemplateId)templateId;
        var template = await RlsQueryRunner.RunAsync(
            dbContext,
            () => dbContext.Templates.AsNoTracking().Include(t => t.Versions).SingleOrDefaultAsync(t => t.Id == id, ct),
            ct);

        if (template is null)
        {
            return null;
        }

        var version = template.Versions.SingleOrDefault(v => v.VersionNumber == versionNumber);
        return version is null ? null : MapManifest(template, version);
    }

    private async Task<PublishedTemplateManifest?> LoadFromDbBySlugAsync(
        string normalizedSlug,
        int? explicitVersion,
        CancellationToken ct)
    {
        var slugVo = TemplateSlug.Create(normalizedSlug);
        var template = await RlsQueryRunner.RunAsync(
            dbContext,
            () => dbContext.Templates.AsNoTracking().Include(t => t.Versions).SingleOrDefaultAsync(t => t.Slug == slugVo, ct),
            ct);

        if (template is null)
        {
            return null;
        }

        var versionNumber = explicitVersion ?? template.PublishedVersionNumber;
        if (versionNumber is null)
        {
            return null;
        }

        var version = template.Versions.SingleOrDefault(v => v.VersionNumber == versionNumber.Value);
        return version is null ? null : MapManifest(template, version);
    }

    private static PublishedTemplateManifest MapManifest(Template template, TemplateVersion version) =>
        new()
        {
            TemplateId = template.Id.Value,
            TenantId = template.TenantId.Value,
            Slug = template.Slug.Value,
            VersionNumber = version.VersionNumber,
            Format = version.Format.ToString(),
            StorageKey = version.StorageKey,
            Sha256Hex = version.Sha256Hex.Value,
            VariableSchemaJson = version.VariableSchema,
            RenderProfile = version.RenderProfile.ToDto(),
            DatasetBindings = [.. version.DatasetBindings.Select(b => new DatasetBindingDto
            {
                Alias = b.Alias,
                ParameterMap = b.ParameterMap,
            })],
            IsActive = template.IsActive,
        };
}
