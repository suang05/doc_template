using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Identity.Abstractions;

namespace SmkDoc.Application.Features.Identity.Login;

[AllowAnonymousTenant]
public sealed record LoginCommand(string Email, string Password) : IRequest<AuthTokensDto>;
