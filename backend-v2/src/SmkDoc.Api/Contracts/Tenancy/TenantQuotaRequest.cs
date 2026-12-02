using System.Diagnostics.CodeAnalysis;

namespace SmkDoc.Api.Contracts.Tenancy;

[ExcludeFromCodeCoverage]
public sealed record TenantQuotaRequest
{
    public required int MaxTemplatesPerTenant { get; init; }

    public required int MaxDocumentsPerMonth { get; init; }

    public required int MaxBatchItems { get; init; }

    public required int MaxStorageMb { get; init; }

    public required int RetentionDays { get; init; }
}
