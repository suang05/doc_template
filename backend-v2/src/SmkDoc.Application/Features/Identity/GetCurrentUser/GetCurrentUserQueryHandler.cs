using MediatR;
using SmkDoc.Application.Features.Identity.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Identity;

namespace SmkDoc.Application.Features.Identity.GetCurrentUser;

public sealed class GetCurrentUserQueryHandler(IIdentityReadModel readModel)
    : IRequestHandler<GetCurrentUserQuery, CurrentUserDto>
{
    public async Task<CurrentUserDto> Handle(GetCurrentUserQuery request, CancellationToken cancellationToken) =>
        await readModel.GetCurrentUserAsync(request.UserId, cancellationToken)
        ?? throw NotFoundException.For<User>(request.UserId);
}
