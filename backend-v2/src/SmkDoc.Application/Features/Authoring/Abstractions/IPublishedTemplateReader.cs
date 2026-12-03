namespace SmkDoc.Application.Features.Authoring.Abstractions;

public interface IPublishedTemplateReader
{
    Task<PublishedTemplateManifest?> GetPublishedBySlugAsync(
        Guid tenantId,
        string slug,
        int? explicitVersion,
        CancellationToken ct);

    Task<PublishedTemplateManifest?> GetVersionByIdAsync(
        Guid tenantId,
        Guid templateId,
        int versionNumber,
        CancellationToken ct);
}
