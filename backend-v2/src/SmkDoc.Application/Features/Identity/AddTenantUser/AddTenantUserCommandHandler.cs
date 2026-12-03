using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Identity.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Identity;

namespace SmkDoc.Application.Features.Identity.AddTenantUser;

public sealed class AddTenantUserCommandHandler(
    ITenantContext tenantContext,
    IUserRepository userRepository,
    IPasswordHasher passwordHasher,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<AddTenantUserCommand, TenantMemberDto>
{
    public async Task<TenantMemberDto> Handle(AddTenantUserCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var email = EmailAddress.Create(request.Email);
        if (!Enum.TryParse<TenantRole>(request.TenantRole, ignoreCase: true, out var role) || role == TenantRole.None)
        {
            throw DomainValidationException.InvalidFormat(nameof(request.TenantRole), request.TenantRole);
        }

        var user = await ResolveOrCreateUserAsync(request, tenantId, email, role, cancellationToken);
        await unitOfWork.CommitAsync(cancellationToken);

        var membership = user.Memberships.Single(m => m.TenantId == tenantId);
        return new TenantMemberDto
        {
            UserId = user.Id.Value,
            Email = user.Email.Value,
            DisplayName = user.DisplayName,
            TenantRole = membership.TenantRole.ToString(),
            IsActive = user.IsActive,
            JoinedAt = membership.JoinedAt,
        };
    }

    private async Task<User> ResolveOrCreateUserAsync(
        AddTenantUserCommand request,
        Domain.Common.TenantId tenantId,
        EmailAddress email,
        TenantRole role,
        CancellationToken ct)
    {
        var now = timeProvider.GetUtcNow();
        var existing = await userRepository.FindByEmailAsync(email, ct);
        if (existing is not null)
        {
            var user = await userRepository.FindByIdWithTenantMembershipAsync(existing.Id, tenantId, ct) ?? existing;
            user.AssignToTenant(tenantId, role, now);
            return user;
        }

        if (string.IsNullOrWhiteSpace(request.InitialPassword))
        {
            throw DomainValidationException.Required(nameof(request.InitialPassword));
        }

        var displayName = string.IsNullOrWhiteSpace(request.DisplayName) ? email.Value : request.DisplayName;
        var created = User.Create(email, passwordHasher.Hash(request.InitialPassword), displayName, SystemRole.User, now);
        created.AssignToTenant(tenantId, role, now);
        userRepository.Add(created);
        return created;
    }
}
