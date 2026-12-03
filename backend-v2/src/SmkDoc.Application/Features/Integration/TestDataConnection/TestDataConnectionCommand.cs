using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Integration;

namespace SmkDoc.Application.Features.Integration.TestDataConnection;

public sealed record TestDataConnectionCommand(Guid ConnectionId) : IRequest<ConnectivityCheckDto>;

public sealed class TestDataConnectionCommandHandler(
    IDataConnectionRepository connectionRepository,
    ISecretEncryptor secretEncryptor,
    IDataConnectionTester connectionTester) : IRequestHandler<TestDataConnectionCommand, ConnectivityCheckDto>
{
    public async Task<ConnectivityCheckDto> Handle(TestDataConnectionCommand request, CancellationToken cancellationToken)
    {
        var connection = await connectionRepository.FindByIdAsync((DataConnectionId)request.ConnectionId, cancellationToken)
            ?? throw NotFoundException.For<DataConnection>(request.ConnectionId);

        var plainConnectionString = secretEncryptor.Decrypt(connection.EncryptedConnectionString);
        return await connectionTester.TestConnectivityAsync(
            connection.TenantId.Value,
            connection.Provider,
            plainConnectionString,
            cancellationToken);
    }
}
