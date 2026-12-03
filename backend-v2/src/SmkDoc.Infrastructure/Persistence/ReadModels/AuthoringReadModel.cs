using System.Data;
using Microsoft.EntityFrameworkCore;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;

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
        var entity = await dbContext.Templates
            .AsNoTracking()
            .Include(t => t.Versions)
            .SingleOrDefaultAsync(t => t.Id == id, ct);

        await tx.CommitAsync(ct);
        return entity?.ToDto();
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

        var versions = await dbContext.TemplateVersions
            .AsNoTracking()
            .Where(v => v.TemplateId == id)
            .OrderByDescending(v => v.VersionNumber)
            .ToListAsync(ct);

        await tx.CommitAsync(ct);
        return [.. versions.Select(v => v.ToDto())];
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
            .SingleOrDefaultAsync(f => f.Id == id, ct);

        await tx.CommitAsync(ct);
        return font?.ToDto();
    }
}
