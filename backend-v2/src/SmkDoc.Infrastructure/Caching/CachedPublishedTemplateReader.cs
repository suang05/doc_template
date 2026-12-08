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
            CacheEntryProfiles.TierBPublishedTemplate,
            cancellationToken: ct);
    }

    public async Task<PublishedTemplateManifest?> GetVersionByIdAsync(
        Guid tenantId,
        Guid templateId,
        int versionNumber,
        CancellationToken ct)
    {
        var id = (TemplateId)templateId;
        var row = await RlsQueryRunner.RunAsync(
            dbContext,
            () => dbContext.TemplateVersions
                .AsNoTracking()
                .Where(v => v.TemplateId == id
                    && v.VersionNumber == versionNumber
                    && v.Status != TemplateVersionStatus.Draft)
                .Join(
                    dbContext.Templates.AsNoTracking(),
                    v => v.TemplateId,
                    t => t.Id,
                    (v, t) => new ManifestProjection(
                        t.Id.Value,
                        t.TenantId.Value,
                        t.Slug.Value,
                        t.IsActive,
                        v.VersionNumber,
                        v.Format,
                        v.StorageKey,
                        v.Sha256Hex.Value,
                        v.VariableSchema,
                        v.RenderProfile,
                        EF.Property<List<DatasetBinding>>(v, "_datasetBindings")))
                .SingleOrDefaultAsync(ct),
            ct);

        return row is null ? null : MapManifest(row);
    }

    private async Task<PublishedTemplateManifest?> LoadFromDbBySlugAsync(
        string normalizedSlug,
        int? explicitVersion,
        CancellationToken ct)
    {
        var slugVo = TemplateSlug.Create(normalizedSlug);
        var row = await RlsQueryRunner.RunAsync(
            dbContext,
            () => dbContext.Templates
                .AsNoTracking()
                .Where(t => t.Slug == slugVo)
                .Join(
                    dbContext.TemplateVersions.AsNoTracking(),
                    t => new { TemplateId = t.Id, VersionNumber = explicitVersion ?? t.PublishedVersionNumber },
                    v => new { v.TemplateId, VersionNumber = (int?)v.VersionNumber },
                    (t, v) => new { t, v })
                .Where(x => x.v.Status != TemplateVersionStatus.Draft)
                .Select(x => new ManifestProjection(
                    x.t.Id.Value,
                    x.t.TenantId.Value,
                    x.t.Slug.Value,
                    x.t.IsActive,
                    x.v.VersionNumber,
                    x.v.Format,
                    x.v.StorageKey,
                    x.v.Sha256Hex.Value,
                    x.v.VariableSchema,
                    x.v.RenderProfile,
                    EF.Property<List<DatasetBinding>>(x.v, "_datasetBindings")))
                .SingleOrDefaultAsync(ct),
            ct);

        return row is null ? null : MapManifest(row);
    }

    private static PublishedTemplateManifest MapManifest(ManifestProjection row) =>
        new()
        {
            TemplateId = row.TemplateId,
            TenantId = row.TenantId,
            Slug = row.Slug,
            VersionNumber = row.VersionNumber,
            Format = row.Format.ToString(),
            StorageKey = row.StorageKey,
            Sha256Hex = row.Sha256Hex,
            VariableSchemaJson = row.VariableSchema,
            RenderProfile = row.RenderProfile.ToDto(),
            DatasetBindings = [.. row.DatasetBindings.Select(b => new DatasetBindingDto
            {
                Alias = b.Alias,
                ParameterMap = b.ParameterMap,
            })],
            IsActive = row.IsActive,
        };

    private sealed record ManifestProjection(
        Guid TemplateId,
        Guid TenantId,
        string Slug,
        bool IsActive,
        int VersionNumber,
        TemplateFormat Format,
        string StorageKey,
        string Sha256Hex,
        string VariableSchema,
        RenderProfile RenderProfile,
        List<DatasetBinding> DatasetBindings);
}
