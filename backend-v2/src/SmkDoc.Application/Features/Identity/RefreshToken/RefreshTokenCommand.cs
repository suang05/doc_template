using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Identity.Abstractions;

namespace SmkDoc.Application.Features.Identity.RefreshToken;

[AllowAnonymousTenant]
public sealed record RefreshTokenCommand(string RefreshToken) : IRequest<AuthTokensDto>;
