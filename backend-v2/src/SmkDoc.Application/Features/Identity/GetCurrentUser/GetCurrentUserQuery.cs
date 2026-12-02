using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Identity.Abstractions;

namespace SmkDoc.Application.Features.Identity.GetCurrentUser;

[AllowAnonymousTenant]
public sealed record GetCurrentUserQuery(Guid UserId) : IRequest<CurrentUserDto>;
