using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Domain.Identity;

public sealed class User : AggregateRoot<UserId>
{
    private readonly List<TenantMember> _memberships = [];

    private User()
    {
    }

    public EmailAddress Email { get; private set; } = null!;

    public string PasswordHash { get; private set; } = string.Empty;

    public string DisplayName { get; private set; } = string.Empty;

    public SystemRole SystemRole { get; private set; }

    public bool IsActive { get; private set; }

    public IReadOnlyCollection<TenantMember> Memberships => _memberships.AsReadOnly();

    public static User Create(
        EmailAddress email,
        string passwordHash,
        string displayName,
        SystemRole systemRole,
        DateTimeOffset now)
    {
        if (systemRole == SystemRole.None)
        {
            throw DomainValidationException.Required(nameof(SystemRole));
        }

        var user = new User
        {
            Id = UserId.New(),
            Email = email,
            PasswordHash = Guard.NotNullOrWhiteSpace(passwordHash, 100),
            DisplayName = Guard.NotNullOrWhiteSpace(displayName, 150),
            SystemRole = systemRole,
            IsActive = true,
        };
        user.InitializeRoot(now);
        return user;
    }

    public void AssignToTenant(TenantId tenantId, TenantRole role, DateTimeOffset now)
    {
        if (role == TenantRole.None)
        {
            throw DomainValidationException.Required(nameof(TenantRole));
        }

        var existing = _memberships.SingleOrDefault(m => m.TenantId == tenantId);
        if (existing is not null)
        {
            existing.ChangeRole(role);
        }
        else
        {
            _memberships.Add(TenantMember.Create(tenantId, Id, role, now));
        }

        SetUpdated(now);
    }

    public void RemoveFromTenant(TenantId tenantId, DateTimeOffset now)
    {
        var existing = _memberships.SingleOrDefault(m => m.TenantId == tenantId)
            ?? throw NotFoundException.For<TenantMember>(Id.Value);

        _memberships.Remove(existing);
        SetUpdated(now);
    }

    public void Deactivate(DateTimeOffset now)
    {
        if (!IsActive)
        {
            throw new BusinessRuleViolationException("User is already inactive.", ErrorCodes.ResourceConflict);
        }

        IsActive = false;
        SetUpdated(now);
    }

    public void Activate(DateTimeOffset now)
    {
        if (IsActive)
        {
            throw new BusinessRuleViolationException("User is already active.", ErrorCodes.ResourceConflict);
        }

        IsActive = true;
        SetUpdated(now);
    }
}
