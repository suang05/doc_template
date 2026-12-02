using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Features.Identity.Abstractions;

public interface IIdentityReadModel
{
    Task<CurrentUserDto?> GetCurrentUserAsync(Guid userId, CancellationToken ct);

    Task<PagedResult<UserSummaryDto>> ListManagementUsersAsync(int page, int pageSize, string? search, CancellationToken ct);

    Task<PagedResult<TenantMemberDto>> ListTenantMembersAsync(int page, int pageSize, string? search, CancellationToken ct);

    Task<TenantMemberDto?> GetTenantMemberAsync(Guid userId, CancellationToken ct);

    Task<PagedResult<ApiKeySummaryDto>> ListApiKeysAsync(int page, int pageSize, CancellationToken ct);
}
