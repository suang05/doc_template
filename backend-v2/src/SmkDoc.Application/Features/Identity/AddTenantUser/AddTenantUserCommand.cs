using MediatR;
using SmkDoc.Application.Features.Identity.Abstractions;

namespace SmkDoc.Application.Features.Identity.AddTenantUser;

public sealed record AddTenantUserCommand : IRequest<TenantMemberDto>
{
    public required string Email { get; init; }

    public required string TenantRole { get; init; }

    public string? DisplayName { get; init; }

    public string? InitialPassword { get; init; }
}
