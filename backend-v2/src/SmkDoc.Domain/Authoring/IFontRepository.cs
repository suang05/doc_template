namespace SmkDoc.Domain.Authoring;

public interface IFontRepository
{
    Task<Font?> FindByIdAsync(FontId id, CancellationToken ct);

    Task<bool> ExistsBySlugAsync(FontSlug slug, CancellationToken ct);

    void Add(Font font);

    void Remove(Font font);
}
