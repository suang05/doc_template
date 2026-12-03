namespace SmkDoc.Application.Features.Authoring.Abstractions;

public interface IAuthoringCacheInvalidator
{
    Task InvalidateTemplateAsync(Guid tenantId, string slug, CancellationToken ct);

    Task InvalidateFontCatalogAsync(Guid tenantId, CancellationToken ct);
}
