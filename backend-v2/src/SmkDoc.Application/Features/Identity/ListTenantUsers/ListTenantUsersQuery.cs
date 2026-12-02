using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Identity.Abstractions;

namespace SmkDoc.Application.Features.Identity.ListTenantUsers;

public sealed record ListTenantUsersQuery(int Page, int PageSize, string? Search)
    : IRequest<PagedResult<TenantMemberDto>>;
