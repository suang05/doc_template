using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Integration;

namespace SmkDoc.Application.Features.Integration.UpdateDataConnection;

public sealed class UpdateDataConnectionCommandHandler(
    IDataConnectionRepository connectionRepository,
    IDataConnectionTester connectionTester,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<UpdateDataConnectionCommand, DataConnectionDto>
{
    public async Task<DataConnectionDto> Handle(UpdateDataConnectionCommand request, CancellationToken cancellationToken)
    {
        var entity = await connectionRepository.FindByIdAsync((DataConnectionId)request.ConnectionId, cancellationToken)
            ?? throw NotFoundException.For<DataConnection>(request.ConnectionId);

        entity.EnsureVersionMatches(request.ExpectedVersion);
        if (await connectionRepository.ExistsByNameAsync(request.Name.Trim(), entity.Id, cancellationToken))
        {
            throw new ConflictException($"A data connection named '{request.Name.Trim()}' already exists.");
        }

        var provider = Enum.Parse<DatabaseProvider>(request.Provider, ignoreCase: true);
        var encrypted = string.IsNullOrWhiteSpace(request.ConnectionString)
            ? null
            : connectionTester.ValidateAndEncrypt(provider, request.ConnectionString);

        entity.Update(
            new DataConnectionUpdateInput
            {
                Name = request.Name,
                Provider = provider,
                EncryptedConnectionString = encrypted,
                IsActive = request.IsActive,
                ExpectedVersion = request.ExpectedVersion,
            },
            timeProvider.GetUtcNow());

        await unitOfWork.CommitAsync(cancellationToken);
        return entity.ToDto();
    }
}
