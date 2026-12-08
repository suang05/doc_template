using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Integration;

namespace SmkDoc.Application.Features.Integration.DeleteDataset;

public sealed class DeleteDatasetCommandHandler(
    IDatasetRepository datasetRepository,
    IDatasetCacheInvalidator cacheInvalidator,
    IUnitOfWork unitOfWork) : IRequestHandler<DeleteDatasetCommand, Unit>
{
    public async Task<Unit> Handle(DeleteDatasetCommand request, CancellationToken cancellationToken)
    {
        var dataset = await datasetRepository.FindByIdAsync((DatasetId)request.DatasetId, cancellationToken)
            ?? throw NotFoundException.For<Dataset>(request.DatasetId);

        datasetRepository.Remove(dataset);
        await unitOfWork.CommitAsync(cancellationToken);
        await cacheInvalidator.InvalidateDatasetAsync(dataset.TenantId.Value, dataset.Id.Value, cancellationToken);
        return Unit.Value;
    }
}
