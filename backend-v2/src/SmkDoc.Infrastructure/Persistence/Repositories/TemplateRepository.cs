using Microsoft.EntityFrameworkCore;
using SmkDoc.Domain.Authoring;

namespace SmkDoc.Infrastructure.Persistence.Repositories;

public sealed class TemplateRepository(AppDbContext dbContext) : ITemplateRepository
{
    public Task<Template?> FindByIdAsync(TemplateId id, CancellationToken ct) =>
        RlsQueryRunner.RunAsync(dbContext, () => dbContext.Templates.SingleOrDefaultAsync(t => t.Id == id, ct), ct);

    public Task<Template?> FindByIdWithVersionsAsync(TemplateId id, CancellationToken ct) =>
        RlsQueryRunner.RunAsync(
            dbContext,
            () => dbContext.Templates
                .Include(t => t.Versions)
                .SingleOrDefaultAsync(t => t.Id == id, ct),
            ct);

    public Task<bool> ExistsBySlugAsync(TemplateSlug slug, CancellationToken ct) =>
        RlsQueryRunner.RunAsync(dbContext, () => dbContext.Templates.AnyAsync(t => t.Slug == slug, ct), ct);

    public Task<int> CountActiveAsync(CancellationToken ct) =>
        RlsQueryRunner.RunAsync(dbContext, () => dbContext.Templates.CountAsync(t => t.IsActive, ct), ct);

    public void Add(Template entity) => dbContext.Templates.Add(entity);

    public void Remove(Template entity) => dbContext.Templates.Remove(entity);
}
