using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Integration;

namespace SmkDoc.Application.Features.Integration.CreateDataset;

public sealed class CreateDatasetCommandHandler(
    ITenantContext tenantContext,
    IDatasetRepository datasetRepository,
    ISqlQueryGuard sqlQueryGuard,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<CreateDatasetCommand, DatasetDto>
{
    public async Task<DatasetDto> Handle(CreateDatasetCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var alias = DatasetAlias.Create(request.Alias);
        var connectionId = (DataConnectionId)request.DataConnectionId;

        if (!await datasetRepository.ConnectionExistsAsync(connectionId, cancellationToken))
        {
            throw NotFoundException.For<DataConnection>(request.DataConnectionId);
        }

        if (await datasetRepository.ExistsByAliasAsync(alias, cancellationToken))
        {
            throw new ConflictException($"A dataset with alias '{alias.Value}' already exists.");
        }

        sqlQueryGuard.EnsureReadOnlySelect(request.SqlQueryTemplate);

        var dataset = Dataset.Create(
            new DatasetCreationInput
            {
                TenantId = tenantId,
                DataConnectionId = connectionId,
                Alias = alias,
                Name = request.Name,
                SqlQueryTemplate = request.SqlQueryTemplate,
                ParameterSchemaJson = request.ParameterSchemaJson,
                CacheTtlSeconds = request.CacheTtlSeconds,
            },
            timeProvider.GetUtcNow());

        datasetRepository.Add(dataset);
        await unitOfWork.CommitAsync(cancellationToken);
        return dataset.ToDto();
    }
}
