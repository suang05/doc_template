using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Tenancy.Abstractions;

namespace SmkDoc.Application.Features.Tenancy.CreateTenant;

[ControlPlaneRequest]
public sealed record CreateTenantCommand : IRequest<TenantDto>
{
    public required string Slug { get; init; }

    public required string Name { get; init; }

    public TenantQuotaDto? Quota { get; init; }
}
