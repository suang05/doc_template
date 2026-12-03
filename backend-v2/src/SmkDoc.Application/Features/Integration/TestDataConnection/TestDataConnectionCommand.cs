using MediatR;
using SmkDoc.Application.Features.Integration.Abstractions;

namespace SmkDoc.Application.Features.Integration.TestDataConnection;

public sealed record TestDataConnectionCommand(Guid ConnectionId) : IRequest<ConnectivityCheckDto>;
