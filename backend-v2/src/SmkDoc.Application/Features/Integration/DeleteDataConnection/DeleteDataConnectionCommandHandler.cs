using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Integration;

namespace SmkDoc.Application.Features.Integration.DeleteDataConnection;

public sealed class DeleteDataConnectionCommandHandler(
    IDataConnectionRepository connectionRepository,
    IUnitOfWork unitOfWork) : IRequestHandler<DeleteDataConnectionCommand, Unit>
{
    public async Task<Unit> Handle(DeleteDataConnectionCommand request, CancellationToken cancellationToken)
    {
        var id = (DataConnectionId)request.ConnectionId;
        var entity = await connectionRepository.FindByIdAsync(id, cancellationToken)
            ?? throw NotFoundException.For<DataConnection>(request.ConnectionId);

        if (await connectionRepository.HasDependentDatasetsAsync(id, cancellationToken))
        {
            throw new ConflictException("Cannot delete data connection while one or more datasets still reference it.");
        }

        connectionRepository.Remove(entity);
        await unitOfWork.CommitAsync(cancellationToken);
        return Unit.Value;
    }
}
