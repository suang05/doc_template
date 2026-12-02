using SmkDoc.Domain.Common;

namespace SmkDoc.Domain.Tenancy;

public sealed record TenantQuota
{
    public int MaxTemplatesPerTenant { get; init; } = 100;

    public int MaxDocumentsPerMonth { get; init; } = 50_000;

    public int MaxBatchItems { get; init; } = 500;

    public int MaxStorageMb { get; init; } = 10_240;

    public int RetentionDays { get; init; } = 365;

    public static TenantQuota Default() => new();

    public static TenantQuota Create(TenantQuota input) =>
        new()
        {
            MaxTemplatesPerTenant = Guard.InRange(input.MaxTemplatesPerTenant, 1, 10_000),
            MaxDocumentsPerMonth = Guard.InRange(input.MaxDocumentsPerMonth, 1, 10_000_000),
            MaxBatchItems = Guard.InRange(input.MaxBatchItems, 1, 500),
            MaxStorageMb = Guard.InRange(input.MaxStorageMb, 100, 1_048_576),
            RetentionDays = Guard.InRange(input.RetentionDays, 1, 3650),
        };
}
