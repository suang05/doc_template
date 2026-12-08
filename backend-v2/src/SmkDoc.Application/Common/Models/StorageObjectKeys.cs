using System.Globalization;

namespace SmkDoc.Application.Common.Models;

public static class StorageObjectKeys
{
    public static string TemplateSource(Guid tenantId, Guid templateId, Guid versionId, string extension) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"tenants/{tenantId:D}/templates/{templateId:D}/{versionId:D}/template.{extension.TrimStart('.').ToLowerInvariant()}");

    public static string StagedTemplateSource(Guid tenantId, Guid stagedId, string extension) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"tenants/{tenantId:D}/staged/{stagedId:D}/template.{extension.TrimStart('.').ToLowerInvariant()}");

    public static string FontAsset(Guid tenantId, Guid fontId, string slug, string extension) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"tenants/{tenantId:D}/fonts/{fontId:D}/{slug}.{extension.TrimStart('.').ToLowerInvariant()}");

    public static string RenderedDocument(
        Guid tenantId,
        DateTimeOffset timestamp,
        Guid documentId,
        Guid versionId,
        string extension) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"tenants/{tenantId:D}/documents/{timestamp:yyyy}/{timestamp:MM}/{documentId:D}/{versionId:D}.{extension.TrimStart('.').ToLowerInvariant()}");

    public static string JobArchive(Guid tenantId, Guid jobId) =>
        string.Create(CultureInfo.InvariantCulture, $"tenants/{tenantId:D}/jobs/{jobId:D}/archive.zip");

    public static string JobManifest(Guid tenantId, Guid jobId) =>
        string.Create(CultureInfo.InvariantCulture, $"tenants/{tenantId:D}/jobs/{jobId:D}/manifest.json");

    public static string AuditPayload(Guid tenantId, DateTimeOffset timestamp, Guid logId) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"tenants/{tenantId:D}/audit-payloads/{timestamp:yyyy}/{timestamp:MM}/{logId:D}.json.gz");
}
