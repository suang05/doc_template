using MediatR;
using SmkDoc.Application.Features.Integration.Abstractions;

namespace SmkDoc.Application.Features.Integration.CreateDataConnection;

public sealed record CreateDataConnectionCommand : IRequest<DataConnectionDto>
{
    public required string Name { get; init; }

    public required string Provider { get; init; }

    public required string ConnectionString { get; init; }
}
