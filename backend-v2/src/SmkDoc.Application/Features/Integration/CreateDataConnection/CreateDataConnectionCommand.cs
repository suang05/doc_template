using FluentValidation;
using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Integration;

namespace SmkDoc.Application.Features.Integration.CreateDataConnection;

public sealed record CreateDataConnectionCommand : IRequest<DataConnectionDto>
{
    public required string Name { get; init; }

    public required string Provider { get; init; }

    public required string ConnectionString { get; init; }
}

public sealed class CreateDataConnectionCommandValidator : AbstractValidator<CreateDataConnectionCommand>
{
    public CreateDataConnectionCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Provider).Must(p =>
            Enum.TryParse<DatabaseProvider>(p, ignoreCase: true, out var parsed) && parsed != DatabaseProvider.None)
            .WithMessage("Provider must be 'PostgreSql', 'MySql', or 'SqlServer'.");
        RuleFor(x => x.ConnectionString).NotEmpty().MaximumLength(2000);
    }
}

public sealed class CreateDataConnectionCommandHandler(
    ITenantContext tenantContext,
    IDataConnectionRepository connectionRepository,
    ISecretEncryptor secretEncryptor,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<CreateDataConnectionCommand, DataConnectionDto>
{
    public async Task<DataConnectionDto> Handle(CreateDataConnectionCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var trimmedName = request.Name.Trim();
        if (await connectionRepository.ExistsByNameAsync(trimmedName, excludeId: null, cancellationToken))
        {
            throw new ConflictException($"A data connection named '{trimmedName}' already exists.");
        }

        if (!Enum.TryParse<DatabaseProvider>(request.Provider, ignoreCase: true, out var provider)
            || provider == DatabaseProvider.None)
        {
            throw DomainValidationException.InvalidFormat(nameof(request.Provider), request.Provider);
        }

        var encrypted = secretEncryptor.Encrypt(request.ConnectionString.Trim());
        var connection = DataConnection.Create(tenantId, trimmedName, provider, encrypted, timeProvider.GetUtcNow());
        connectionRepository.Add(connection);
        await unitOfWork.CommitAsync(cancellationToken);
        return connection.ToDto();
    }
}
