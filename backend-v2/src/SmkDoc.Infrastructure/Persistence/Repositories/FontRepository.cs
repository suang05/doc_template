using Microsoft.EntityFrameworkCore;
using SmkDoc.Domain.Authoring;

namespace SmkDoc.Infrastructure.Persistence.Repositories;

public sealed class FontRepository(AppDbContext dbContext) : IFontRepository
{
    public Task<Font?> FindByIdAsync(FontId id, CancellationToken ct) =>
        RlsQueryRunner.RunAsync(dbContext, () => dbContext.Fonts.SingleOrDefaultAsync(f => f.Id == id, ct), ct);

    public Task<bool> ExistsBySlugAsync(FontSlug slug, CancellationToken ct) =>
        RlsQueryRunner.RunAsync(dbContext, () => dbContext.Fonts.AnyAsync(f => f.Slug == slug, ct), ct);

    public Task<bool> ExistsByFaceAsync(string familyName, int weight, string style, CancellationToken ct) =>
        RlsQueryRunner.RunAsync(
            dbContext,
            () => dbContext.Fonts.AnyAsync(
                f => f.FamilyName == familyName && f.Weight == weight && f.Style == style,
                ct),
            ct);

    public void Add(Font font) => dbContext.Fonts.Add(font);

    public void Remove(Font font) => dbContext.Fonts.Remove(font);
}
