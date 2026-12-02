using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Tenancy.Abstractions;

namespace SmkDoc.Application.Features.Tenancy.SuspendTenant;

[ControlPlaneRequest]
public sealed record SuspendTenantCommand(Guid TenantId) : IRequest<TenantDto>;
