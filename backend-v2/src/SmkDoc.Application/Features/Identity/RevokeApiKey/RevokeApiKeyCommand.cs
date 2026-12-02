using MediatR;

namespace SmkDoc.Application.Features.Identity.RevokeApiKey;

public sealed record RevokeApiKeyCommand(Guid ApiKeyId) : IRequest<Unit>;
