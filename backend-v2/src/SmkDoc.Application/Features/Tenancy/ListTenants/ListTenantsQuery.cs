using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Tenancy.Abstractions;

namespace SmkDoc.Application.Features.Tenancy.ListTenants;

[ControlPlaneRequest]
public sealed record ListTenantsQuery(int Page, int PageSize, string? Search, string? Sort)
    : IRequest<PagedResult<TenantSummaryDto>>;
