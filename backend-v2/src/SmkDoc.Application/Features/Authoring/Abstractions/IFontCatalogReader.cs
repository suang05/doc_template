namespace SmkDoc.Application.Features.Authoring.Abstractions;

public interface IFontCatalogReader
{
    Task<IReadOnlyList<TenantFontAsset>> ListTenantFontsAsync(Guid tenantId, CancellationToken ct);
}
