using MediatR;
using SmkDoc.Application.Features.Identity.Abstractions;

namespace SmkDoc.Application.Features.Identity.CreateApiKey;

public sealed record CreateApiKeyCommand : IRequest<CreatedApiKeyDto>
{
    public required string Name { get; init; }

    public required string Scope { get; init; }

    public DateTimeOffset? ExpiresAt { get; init; }
}
