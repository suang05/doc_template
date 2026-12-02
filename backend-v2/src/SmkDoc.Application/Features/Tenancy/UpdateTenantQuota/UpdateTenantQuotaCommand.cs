using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Tenancy.Abstractions;

namespace SmkDoc.Application.Features.Tenancy.UpdateTenantQuota;

[ControlPlaneRequest]
public sealed record UpdateTenantQuotaCommand(Guid TenantId, TenantQuotaDto Quota) : IRequest<TenantDto>;
