using FluentValidation;
using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Integration;

namespace SmkDoc.Application.Features.Integration.UpdateDataset;

public sealed record UpdateDatasetCommand : IRequest<DatasetDto>
{
    public required Guid DatasetId { get; init; }

    public required Guid DataConnectionId { get; init; }

    public required string Name { get; init; }

    public required string SqlQueryTemplate { get; init; }

    public string? ParameterSchemaJson { get; init; }

    public required int CacheTtlSeconds { get; init; }

    public required long ExpectedVersion { get; init; }
}

public sealed class UpdateDatasetCommandValidator : AbstractValidator<UpdateDatasetCommand>
{
    public UpdateDatasetCommandValidator()
    {
        RuleFor(x => x.DatasetId).NotEmpty();
        RuleFor(x => x.DataConnectionId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(160);
        RuleFor(x => x.SqlQueryTemplate).NotEmpty().MaximumLength(32_000);
        RuleFor(x => x.CacheTtlSeconds).InclusiveBetween(0, 86_400);
        RuleFor(x => x.ExpectedVersion).GreaterThan(0);
    }
}

public sealed class UpdateDatasetCommandHandler(
    IDatasetRepository datasetRepository,
    ISqlQueryGuard sqlQueryGuard,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<UpdateDatasetCommand, DatasetDto>
{
    public async Task<DatasetDto> Handle(UpdateDatasetCommand request, CancellationToken cancellationToken)
    {
        var dataset = await datasetRepository.FindByIdAsync((DatasetId)request.DatasetId, cancellationToken)
            ?? throw NotFoundException.For<Dataset>(request.DatasetId);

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
        return dataset.ToDto();
    }
}
