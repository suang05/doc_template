using System.Globalization;

namespace SmkDoc.Infrastructure.Caching;

public static class CacheKeys
{
    public static string AuthKey(string keyPrefix) => $"auth:key:{keyPrefix}";

    public static string UserStatus(Guid userId) =>
        string.Create(CultureInfo.InvariantCulture, $"auth:user:{userId:D}");

    public static string TenantStatus(Guid tenantId) =>
        string.Create(CultureInfo.InvariantCulture, $"tenant:status:{tenantId:D}");

    public static string PublishedTemplate(Guid tenantId, string slug) =>
        string.Create(CultureInfo.InvariantCulture, $"tpl:pub:{tenantId:D}:{slug}");

    public static string FontCatalog(Guid tenantId) =>
        string.Create(CultureInfo.InvariantCulture, $"font:cat:{tenantId:D}");

    public static string DatasetResult(Guid tenantId, Guid datasetId, long version, string paramsSha256) =>
        string.Create(CultureInfo.InvariantCulture, $"ds:{tenantId:D}:{datasetId:D}:v{version}:{paramsSha256}");

    public static string DatasetTag(Guid tenantId, Guid datasetId) =>
        string.Create(CultureInfo.InvariantCulture, $"ds-tag:{tenantId:D}:{datasetId:D}");

    public static string StagedTemplate(Guid tenantId, Guid stagedId) =>
        string.Create(CultureInfo.InvariantCulture, $"staged:{tenantId:D}:{stagedId:D}");

    public static string RateLimit(string policy, string partitionKey) =>
        $"rl:{policy}:{partitionKey}";
}
