using MediatR;
using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Features.Identity.Logout;

[AllowAnonymousTenant]
public sealed record LogoutCommand(string RefreshToken) : IRequest<Unit>;
