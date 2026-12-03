using MediatR;
using SmkDoc.Application.Features.Integration.Abstractions;

namespace SmkDoc.Application.Features.Integration.CreateDataset;

public sealed record CreateDatasetCommand : IRequest<DatasetDto>
{
    public required Guid DataConnectionId { get; init; }

    public required string Alias { get; init; }

    public required string Name { get; init; }

    public required string SqlQueryTemplate { get; init; }

    public string? ParameterSchemaJson { get; init; }

    public int CacheTtlSeconds { get; init; }
}
