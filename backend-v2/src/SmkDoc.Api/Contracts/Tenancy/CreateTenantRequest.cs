using System.Diagnostics.CodeAnalysis;

namespace SmkDoc.Api.Contracts.Tenancy;

[ExcludeFromCodeCoverage]
public sealed record CreateTenantRequest
{
    public required string Slug { get; init; }

    public required string Name { get; init; }

    public TenantQuotaRequest? Quota { get; init; }
}
