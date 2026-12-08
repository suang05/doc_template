using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Integration;

namespace SmkDoc.Application.Features.Integration.UpdateDataset;

public sealed class UpdateDatasetCommandHandler(
    IDatasetRepository datasetRepository,
    ISqlQueryGuard sqlQueryGuard,
    IDatasetCacheInvalidator cacheInvalidator,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<UpdateDatasetCommand, DatasetDto>
{
    public async Task<DatasetDto> Handle(UpdateDatasetCommand request, CancellationToken cancellationToken)
    {
        var dataset = await datasetRepository.FindByIdAsync((DatasetId)request.DatasetId, cancellationToken)
            ?? throw NotFoundException.For<Dataset>(request.DatasetId);

        dataset.EnsureVersionMatches(request.ExpectedVersion);

        var connectionId = (DataConnectionId)request.DataConnectionId;
        if (!await datasetRepository.ConnectionExistsAsync(connectionId, cancellationToken))
        {
            throw NotFoundException.For<DataConnection>(request.DataConnectionId);
        }

        sqlQueryGuard.EnsureReadOnlySelect(request.SqlQueryTemplate);

        dataset.Update(
            new DatasetUpdateInput
            {
                DataConnectionId = connectionId,
                Name = request.Name,
                SqlQueryTemplate = request.SqlQueryTemplate,
                ParameterSchemaJson = request.ParameterSchemaJson,
                CacheTtlSeconds = request.CacheTtlSeconds,
                ExpectedVersion = request.ExpectedVersion,
            },
            timeProvider.GetUtcNow());

        await unitOfWork.CommitAsync(cancellationToken);
        await cacheInvalidator.InvalidateDatasetAsync(dataset.TenantId.Value, dataset.Id.Value, cancellationToken);
        return dataset.ToDto();
    }
}
