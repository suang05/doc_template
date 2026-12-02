using MediatR;
using SmkDoc.Application.Features.Identity.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Identity;

namespace SmkDoc.Application.Features.Identity.GetTenantUserById;

public sealed class GetTenantUserByIdQueryHandler(IIdentityReadModel readModel)
    : IRequestHandler<GetTenantUserByIdQuery, TenantMemberDto>
{
    public async Task<TenantMemberDto> Handle(GetTenantUserByIdQuery request, CancellationToken cancellationToken) =>
        await readModel.GetTenantMemberAsync(request.UserId, cancellationToken)
        ?? throw NotFoundException.For<TenantMember>(request.UserId);
}
