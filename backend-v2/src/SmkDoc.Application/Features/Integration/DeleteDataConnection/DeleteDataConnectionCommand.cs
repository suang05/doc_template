using MediatR;

namespace SmkDoc.Application.Features.Integration.DeleteDataConnection;

public sealed record DeleteDataConnectionCommand(Guid ConnectionId) : IRequest<Unit>;
