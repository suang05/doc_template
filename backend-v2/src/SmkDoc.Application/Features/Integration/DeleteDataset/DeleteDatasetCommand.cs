using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Integration;

namespace SmkDoc.Application.Features.Integration.DeleteDataset;

public sealed record DeleteDatasetCommand(Guid DatasetId) : IRequest<Unit>;

public sealed class DeleteDatasetCommandHandler(
    IDatasetRepository datasetRepository,
    IUnitOfWork unitOfWork) : IRequestHandler<DeleteDatasetCommand, Unit>
{
    public async Task<Unit> Handle(DeleteDatasetCommand request, CancellationToken cancellationToken)
    {
        var dataset = await datasetRepository.FindByIdAsync((DatasetId)request.DatasetId, cancellationToken)
            ?? throw NotFoundException.For<Dataset>(request.DatasetId);

        datasetRepository.Remove(dataset);
        await unitOfWork.CommitAsync(cancellationToken);
        return Unit.Value;
    }
}
