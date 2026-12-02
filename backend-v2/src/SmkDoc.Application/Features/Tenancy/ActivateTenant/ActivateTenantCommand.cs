using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Tenancy.Abstractions;

namespace SmkDoc.Application.Features.Tenancy.ActivateTenant;

[ControlPlaneRequest]
public sealed record ActivateTenantCommand(Guid TenantId) : IRequest<TenantDto>;
