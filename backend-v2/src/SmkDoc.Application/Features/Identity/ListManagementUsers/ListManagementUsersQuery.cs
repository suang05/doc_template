using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Identity.Abstractions;

namespace SmkDoc.Application.Features.Identity.ListManagementUsers;

[ControlPlaneRequest]
public sealed record ListManagementUsersQuery(int Page, int PageSize, string? Search)
    : IRequest<PagedResult<UserSummaryDto>>;
