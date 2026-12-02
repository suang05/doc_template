using System.Diagnostics.CodeAnalysis;

namespace SmkDoc.Application.Features.Tenancy.Abstractions;

[ExcludeFromCodeCoverage]
public sealed record TenantQuotaDto
{
    public int MaxTemplatesPerTenant { get; init; }

    public int MaxDocumentsPerMonth { get; init; }

    public int MaxBatchItems { get; init; }

    public int MaxStorageMb { get; init; }

    public int RetentionDays { get; init; }
}
