using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Tenancy.Abstractions;

namespace SmkDoc.Application.Features.Tenancy.UpdateTenant;

[ControlPlaneRequest]
public sealed record UpdateTenantCommand : IRequest<TenantDto>
{
    public required Guid TenantId { get; init; }

    public required string Name { get; init; }

    public string? WebhookCallbackUrl { get; init; }

    public string? WebhookHmacSecret { get; init; }

    public bool? WebhookEnabled { get; init; }

    public bool ClearWebhook { get; init; }

    public IReadOnlyList<string>? AllowedEgressCidrs { get; init; }
}
