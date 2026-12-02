using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Tenancy.Abstractions;

namespace SmkDoc.Application.Features.Tenancy.GetTenantById;

[ControlPlaneRequest]
public sealed record GetTenantByIdQuery(Guid TenantId) : IRequest<TenantDto>;
