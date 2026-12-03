namespace SmkDoc.Domain.Authoring;

public interface ITemplateRepository
{
    Task<Template?> FindByIdAsync(TemplateId id, CancellationToken ct);

    Task<Template?> FindByIdWithVersionsAsync(TemplateId id, CancellationToken ct);

    Task<bool> ExistsBySlugAsync(TemplateSlug slug, CancellationToken ct);

    Task<int> CountActiveAsync(CancellationToken ct);

    Task<int> GetTenantMaxTemplatesLimitAsync(CancellationToken ct);

    void Add(Template entity);

    void Remove(Template entity);
}
