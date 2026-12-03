namespace SmkDoc.Application.Features.Authoring.Abstractions;

public interface ITemplateAssetIngestor
{
    DateTimeOffset UtcNow { get; }

    Task<StoredTemplateAsset> ScanHashAndUploadAsync(
        TemplateAssetUploadInput input,
        CancellationToken ct);

    Task<StagedTemplateRecord> StageAndUploadAsync(
        Guid tenantId,
        string fileName,
        Stream source,
        CancellationToken ct);

    Task<StagedTemplateRecord?> GetStagedAsync(
        Guid tenantId,
        Guid stagedId,
        CancellationToken ct);

    Task<string> PromoteStagedAsync(
        StagedTemplateRecord staged,
        Guid templateId,
        int versionNumber,
        CancellationToken ct);

    Task TryCleanupStagedAsync(
        Guid tenantId,
        StagedTemplateRecord staged,
        CancellationToken ct);

    Task TryDeleteOrphanAsync(string storageKey, CancellationToken ct);

    Task AuditStoredTemplateAsync(
        TemplatePublishAuditInput input,
        CancellationToken ct);

    Task<PayloadValidationResultDto> ValidatePayloadAsync(
        string variableSchemaJson,
        string payloadJson,
        CancellationToken ct);
}
