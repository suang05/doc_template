using MediatR;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Integration;

namespace SmkDoc.Application.Features.Integration.GetDataConnectionById;

public sealed record GetDataConnectionByIdQuery(Guid ConnectionId) : IRequest<DataConnectionDto>;

public sealed class GetDataConnectionByIdQueryHandler(IIntegrationReadModel readModel)
    : IRequestHandler<GetDataConnectionByIdQuery, DataConnectionDto>
{
    public async Task<DataConnectionDto> Handle(GetDataConnectionByIdQuery request, CancellationToken cancellationToken) =>
        await readModel.GetConnectionByIdAsync(request.ConnectionId, cancellationToken)
        ?? throw NotFoundException.For<DataConnection>(request.ConnectionId);
}
