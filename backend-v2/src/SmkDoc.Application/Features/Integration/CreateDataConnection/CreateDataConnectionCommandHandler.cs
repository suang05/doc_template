using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Integration;

namespace SmkDoc.Application.Features.Integration.CreateDataConnection;

public sealed class CreateDataConnectionCommandHandler(
    ITenantContext tenantContext,
    IDataConnectionRepository connectionRepository,
    IDataConnectionTester connectionTester,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<CreateDataConnectionCommand, DataConnectionDto>
{
    public async Task<DataConnectionDto> Handle(CreateDataConnectionCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var provider = Enum.Parse<DatabaseProvider>(request.Provider, ignoreCase: true);
        var encrypted = connectionTester.ValidateAndEncrypt(provider, request.ConnectionString);

        if (await connectionRepository.ExistsByNameAsync(request.Name.Trim(), excludeId: null, cancellationToken))
        {
            throw new ConflictException($"A data connection named '{request.Name.Trim()}' already exists.");
        }

        var entity = DataConnection.Create(tenantId, request.Name, provider, encrypted, timeProvider.GetUtcNow());
        connectionRepository.Add(entity);
        await unitOfWork.CommitAsync(cancellationToken);
        return entity.ToDto();
    }
}
