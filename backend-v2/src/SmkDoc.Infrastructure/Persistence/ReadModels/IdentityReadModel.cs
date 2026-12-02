using System.Data;
using Microsoft.EntityFrameworkCore;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Identity.Abstractions;
using SmkDoc.Domain.Identity;

namespace SmkDoc.Infrastructure.Persistence.ReadModels;

public sealed class IdentityReadModel(AppDbContext dbContext) : IIdentityReadModel
{
    public Task<CurrentUserDto?> GetCurrentUserAsync(Guid userId, CancellationToken ct)
    {
        var id = (UserId)userId;
        return dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == id)
            .Select(u => new CurrentUserDto
            {
                Id = u.Id.Value,
                Email = u.Email.Value,
                DisplayName = u.DisplayName,
                SystemRole = u.SystemRole.ToString(),
                IsActive = u.IsActive,
            })
            .SingleOrDefaultAsync(ct);
    }

    public async Task<PagedResult<UserSummaryDto>> ListManagementUsersAsync(
        int page,
        int pageSize,
        string? search,
        CancellationToken ct)
    {
        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 100);

        var query = dbContext.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(u => EF.Functions.ILike(u.DisplayName, $"%{term}%"));
        }

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(u => u.CreatedAt)
            .ThenBy(u => u.Id)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(u => new UserSummaryDto
            {
                Id = u.Id.Value,
                Email = u.Email.Value,
                DisplayName = u.DisplayName,
                SystemRole = u.SystemRole.ToString(),
                IsActive = u.IsActive,
                Version = u.Version,
                CreatedAt = u.CreatedAt,
            })
            .ToListAsync(ct);

        return new PagedResult<UserSummaryDto>(items, safePage, safeSize, totalCount);
    }

    public async Task<PagedResult<TenantMemberDto>> ListTenantMembersAsync(
        int page,
        int pageSize,
        string? search,
        CancellationToken ct)
    {
        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 100);

        await using var tx = await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var query = from m in dbContext.TenantMembers.AsNoTracking()
                    join u in dbContext.Users.AsNoTracking() on m.UserId equals u.Id
                    select new { m, u };

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x => EF.Functions.ILike(x.u.DisplayName, $"%{term}%"));
        }

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.m.JoinedAt)
            .ThenBy(x => x.m.UserId)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(x => new TenantMemberDto
            {
                UserId = x.u.Id.Value,
                Email = x.u.Email.Value,
                DisplayName = x.u.DisplayName,
                TenantRole = x.m.TenantRole.ToString(),
                IsActive = x.u.IsActive,
                JoinedAt = x.m.JoinedAt,
            })
            .ToListAsync(ct);

        await tx.CommitAsync(ct);
        return new PagedResult<TenantMemberDto>(items, safePage, safeSize, totalCount);
    }

    public async Task<TenantMemberDto?> GetTenantMemberAsync(Guid userId, CancellationToken ct)
    {
        var id = (UserId)userId;
        await using var tx = await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        var member = await (from m in dbContext.TenantMembers.AsNoTracking()
                            join u in dbContext.Users.AsNoTracking() on m.UserId equals u.Id
                            where m.UserId == id
                            select new TenantMemberDto
                            {
                                UserId = u.Id.Value,
                                Email = u.Email.Value,
                                DisplayName = u.DisplayName,
                                TenantRole = m.TenantRole.ToString(),
                                IsActive = u.IsActive,
                                JoinedAt = m.JoinedAt,
                            })
            .SingleOrDefaultAsync(ct);

        await tx.CommitAsync(ct);
        return member;
    }

    public async Task<PagedResult<ApiKeySummaryDto>> ListApiKeysAsync(int page, int pageSize, CancellationToken ct)
    {
        var safePage = Math.Max(1, page);
        var safeSize = Math.Clamp(pageSize, 1, 100);

        await using var tx = await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var query = dbContext.ApiKeys.AsNoTracking();
        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(k => k.CreatedAt)
            .ThenBy(k => k.Id)
            .Skip((safePage - 1) * safeSize)
            .Take(safeSize)
            .Select(k => new ApiKeySummaryDto
            {
                Id = k.Id.Value,
                Name = k.Name,
                KeyPrefix = k.KeyPrefix,
                Scope = k.Scope.ToString(),
                ExpiresAt = k.ExpiresAt,
                RevokedAt = k.RevokedAt,
                Version = k.Version,
                CreatedAt = k.CreatedAt,
            })
            .ToListAsync(ct);

        await tx.CommitAsync(ct);
        return new PagedResult<ApiKeySummaryDto>(items, safePage, safeSize, totalCount);
    }
}
