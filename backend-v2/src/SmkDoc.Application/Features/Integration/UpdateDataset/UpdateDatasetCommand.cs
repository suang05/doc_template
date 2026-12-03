using MediatR;
using SmkDoc.Application.Features.Integration.Abstractions;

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
