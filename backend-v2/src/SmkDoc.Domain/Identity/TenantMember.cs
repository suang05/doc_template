using SmkDoc.Domain.Common;

namespace SmkDoc.Domain.Identity;

public sealed class TenantMember : IMustHaveTenant
{
    private TenantMember()
    {
    }

    public TenantId TenantId { get; private init; }

    public UserId UserId { get; private init; }

    public TenantRole TenantRole { get; private set; }

    public DateTimeOffset JoinedAt { get; private init; }

    internal static TenantMember Create(TenantId tenantId, UserId userId, TenantRole role, DateTimeOffset now) =>
        new()
        {
            TenantId = tenantId,
            UserId = userId,
            TenantRole = role,
            JoinedAt = now,
        };

    internal void ChangeRole(TenantRole role) => TenantRole = role;
}
