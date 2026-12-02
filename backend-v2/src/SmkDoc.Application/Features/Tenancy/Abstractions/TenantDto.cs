using System.Diagnostics.CodeAnalysis;
using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Features.Tenancy.Abstractions;

[ExcludeFromCodeCoverage]
public sealed record TenantDto : IVersionedDto
{
    public required Guid Id { get; init; }

    public required string Slug { get; init; }

    public required string Name { get; init; }

    public required string Status { get; init; }

    public required TenantQuotaDto Quota { get; init; }

    public WebhookConfigDto? WebhookConfig { get; init; }

    public required IReadOnlyList<string> AllowedEgressCidrs { get; init; }

    public required long Version { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset UpdatedAt { get; init; }
}
