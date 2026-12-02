using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Identity;

namespace SmkDoc.Application.Features.Identity.RemoveTenantUser;

public sealed class RemoveTenantUserCommandHandler(
    ITenantContext tenantContext,
    IUserRepository userRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<RemoveTenantUserCommand, Unit>
{
    public async Task<Unit> Handle(RemoveTenantUserCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var user = await userRepository.FindByIdWithTenantMembershipAsync((UserId)request.UserId, tenantId, cancellationToken)
            ?? throw NotFoundException.For<TenantMember>(request.UserId);

        user.RemoveFromTenant(tenantId, timeProvider.GetUtcNow());
        await unitOfWork.CommitAsync(cancellationToken);
        return Unit.Value;
    }
}
