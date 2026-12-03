using MediatR;
using SmkDoc.Application.Features.Integration.Abstractions;

namespace SmkDoc.Application.Features.Integration.UpdateDataConnection;

public sealed record UpdateDataConnectionCommand : IRequest<DataConnectionDto>
{
    public required Guid ConnectionId { get; init; }

    public required string Name { get; init; }

    public required string Provider { get; init; }

    public string? ConnectionString { get; init; }

    public bool? IsActive { get; init; }

    public required long ExpectedVersion { get; init; }
}
