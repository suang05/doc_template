using MediatR;
using SmkDoc.Application.Features.Integration.Abstractions;

namespace SmkDoc.Application.Features.Integration.GetDataConnectionById;

public sealed record GetDataConnectionByIdQuery(Guid ConnectionId) : IRequest<DataConnectionDto>;
