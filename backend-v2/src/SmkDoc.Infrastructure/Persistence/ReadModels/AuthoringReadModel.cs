using System.Data;
using Microsoft.EntityFrameworkCore;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Infrastructure.Persistence.Repositories;

namespace SmkDoc.Infrastructure.Persistence.ReadModels;

public sealed class AuthoringReadModel(AppDbContext dbContext) : ITemplateReadModel, IFontReadModel
{
    public async Task<PagedResult<TemplateSummaryDto>> ListAsync(TemplateListFilter filter, CancellationToken ct)
    {
        var safePage = Math.Max(1, filter.Page);
        var safeSize = Math.Clamp(filter.PageSize, 1, 100);

        await using var tx = await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var query = dbContext.Templates.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.Trim();
            query = query.Where(t => EF.Functions.ILike(t.Name, $"%{term}%"));
        }

        if (!string.IsNullOrWhiteSpace(filter.Category))
        {
            var cat = filter.Category.Trim();
            query = query.Where(t => t.Category == cat);
        }

        var totalCount = await query.CountAsync(ct);
        var ordered = filter.Sort switch
        {
            "name" => query.OrderBy(t => t.Name).ThenBy(t => t.Id),
            "-name" => query.OrderByDescending(t => t.Name).ThenBy(t => t.Id),
            "createdAt" => query.OrderBy(t => t.CreatedAt).ThenBy(t => t.Id),
            "updatedAt" => query.OrderBy(t => t.UpdatedAt).ThenBy(t => t.Id),
            "-updatedAt" => query.OrderByDescending(t => t.UpdatedAt).ThenBy(t => t.Id),
            _ => query.OrderByDescending(t => t.CreatedAt).ThenBy(t => t.Id),
        };

        var items = await ordered
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(t => new TemplateSummaryDto
            {
                Id = t.Id.Value,
                Slug = t.Slug.Value,
                Name = t.Name,
                Category = t.Category,
                PublishedVersionNumber = t.PublishedVersionNumber,
                IsActive = t.IsActive,
                Version = t.Version,
                CreatedAt = t.CreatedAt,
                UpdatedAt = t.UpdatedAt,
            })
            .ToListAsync(ct);

        await tx.CommitAsync(ct);
        return new PagedResult<TemplateSummaryDto>(items, safePage, safeSize, totalCount);
    }

    public async Task<TemplateDto?> GetByIdAsync(Guid templateId, CancellationToken ct)
    {
        var id = (TemplateId)templateId;
        await using var tx = await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var header = await dbContext.Templates
            .AsNoTracking()
            .Where(t => t.Id == id)
            .Select(t => new TemplateSummaryDto
            {
                Id = t.Id.Value,
                Slug = t.Slug.Value,
                Name = t.Name,
                Category = t.Category,
                PublishedVersionNumber = t.PublishedVersionNumber,
                IsActive = t.IsActive,
                Version = t.Version,
                CreatedAt = t.CreatedAt,
                UpdatedAt = t.UpdatedAt,
            })
            .SingleOrDefaultAsync(ct);

        if (header is null)
        {
            await tx.CommitAsync(ct);
            return null;
        }

        var versions = await ProjectVersionsAsync(id, ct);
        await tx.CommitAsync(ct);
        return new TemplateDto
        {
            Id = header.Id,
            Slug = header.Slug,
            Name = header.Name,
            Category = header.Category,
            PublishedVersionNumber = header.PublishedVersionNumber,
            IsActive = header.IsActive,
            Versions = versions,
            Version = header.Version,
            CreatedAt = header.CreatedAt,
            UpdatedAt = header.UpdatedAt,
        };
    }

    public async Task<IReadOnlyList<TemplateVersionDto>?> ListVersionsAsync(Guid templateId, CancellationToken ct)
    {
        var id = (TemplateId)templateId;
        await using var tx = await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        if (!await dbContext.Templates.AsNoTracking().AnyAsync(t => t.Id == id, ct))
        {
            await tx.CommitAsync(ct);
            return null;
        }

        var versions = await ProjectVersionsAsync(id, ct);
        await tx.CommitAsync(ct);
        return versions;
    }

    public Task<TemplateVersionSourceTarget?> FindVersionSourceTargetAsync(
        Guid templateId,
        int versionNumber,
        CancellationToken ct)
    {
        var id = (TemplateId)templateId;
        return RlsQueryRunner.RunAsync(
            dbContext,
            () => (
                from v in dbContext.TemplateVersions.AsNoTracking()
                join t in dbContext.Templates.AsNoTracking() on v.TemplateId equals t.Id
                where v.TemplateId == id && v.VersionNumber == versionNumber
                select new TemplateVersionSourceTarget(
                    t.Slug.Value,
                    v.VersionNumber,
                    v.Format.ToString(),
                    v.StorageKey,
                    v.Sha256Hex.Value))
                .SingleOrDefaultAsync(ct),
            ct);
    }

    Task<PagedResult<FontDto>> IFontReadModel.ListAsync(int page, int pageSize, string? search, CancellationToken ct) =>
        ListFontsAsync(page, pageSize, search, ct);

    Task<FontDto?> IFontReadModel.GetByIdAsync(Guid fontId, CancellationToken ct) =>
        GetFontByIdAsync(fontId, ct);

    private async Task<PagedResult<FontDto>> ListFontsAsync(int page, int pageSize, string? search, CancellationToken ct)
    {
        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 100);

        await using var tx = await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var query = dbContext.Fonts.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(f => EF.Functions.ILike(f.FamilyName, $"%{term}%"));
        }

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderBy(f => f.FamilyName)
            .ThenBy(f => f.Weight)
            .ThenBy(f => f.Id)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(f => new FontDto
            {
                Id = f.Id.Value,
                Slug = f.Slug.Value,
                FileExt = f.FileExt,
                FamilyName = f.FamilyName,
                Weight = f.Weight,
                Style = f.Style,
                Sha256Hex = f.Sha256Hex.Value,
                Version = f.Version,
                CreatedAt = f.CreatedAt,
                UpdatedAt = f.UpdatedAt,
            })
            .ToListAsync(ct);

        await tx.CommitAsync(ct);
        return new PagedResult<FontDto>(items, safePage, safeSize, totalCount);
    }

    private async Task<FontDto?> GetFontByIdAsync(Guid fontId, CancellationToken ct)
    {
        var id = (FontId)fontId;
        await using var tx = await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var font = await dbContext.Fonts
            .AsNoTracking()
            .Where(f => f.Id == id)
            .Select(f => new FontDto
            {
                Id = f.Id.Value,
                Slug = f.Slug.Value,
                FileExt = f.FileExt,
                FamilyName = f.FamilyName,
                Weight = f.Weight,
                Style = f.Style,
                Sha256Hex = f.Sha256Hex.Value,
                Version = f.Version,
                CreatedAt = f.CreatedAt,
                UpdatedAt = f.UpdatedAt,
            })
            .SingleOrDefaultAsync(ct);

        await tx.CommitAsync(ct);
        return font;
    }

    private async Task<IReadOnlyList<TemplateVersionDto>> ProjectVersionsAsync(TemplateId templateId, CancellationToken ct)
    {
        var rows = await RlsQueryRunner.RunAsync(
            dbContext,
            () => dbContext.TemplateVersions
                .AsNoTracking()
                .Where(v => v.TemplateId == templateId)
                .OrderByDescending(v => v.VersionNumber)
                .Select(v => new VersionProjection(
                    v.Id,
                    v.VersionNumber,
                    v.Format,
                    v.Status,
                    v.Sha256Hex.Value,
                    v.VariableSchema,
                    v.RenderProfile,
                    EF.Property<List<DatasetBinding>>(v, "_datasetBindings"),
                    v.PublishedAt,
                    v.CreatedAt))
                .ToListAsync(ct),
            ct);

        return [.. rows.Select(v => new TemplateVersionDto
        {
            Id = v.Id,
            VersionNumber = v.VersionNumber,
            Format = v.Format.ToString(),
            Status = v.Status.ToString(),
            Sha256Hex = v.Sha256Hex,
            VariableSchema = v.VariableSchema,
            RenderProfile = v.RenderProfile.ToDto(),
            DatasetBindings = [.. v.DatasetBindings.Select(b => new DatasetBindingDto
            {
                Alias = b.Alias,
                ParameterMap = b.ParameterMap,
            })],
            PublishedAt = v.PublishedAt,
            CreatedAt = v.CreatedAt,
        })];
    }

    private sealed record VersionProjection(
        Guid Id,
        int VersionNumber,
        TemplateFormat Format,
        TemplateVersionStatus Status,
        string Sha256Hex,
        string VariableSchema,
        RenderProfile RenderProfile,
        List<DatasetBinding> DatasetBindings,
        DateTimeOffset? PublishedAt,
        DateTimeOffset CreatedAt);
}
