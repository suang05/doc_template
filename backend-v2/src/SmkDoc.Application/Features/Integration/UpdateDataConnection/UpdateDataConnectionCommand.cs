using FluentValidation;
using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Integration;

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

public sealed class UpdateDataConnectionCommandValidator : AbstractValidator<UpdateDataConnectionCommand>
{
    public UpdateDataConnectionCommandValidator()
    {
        RuleFor(x => x.ConnectionId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Provider).Must(p =>
            Enum.TryParse<DatabaseProvider>(p, ignoreCase: true, out var parsed) && parsed != DatabaseProvider.None)
            .WithMessage("Provider must be 'PostgreSql', 'MySql', or 'SqlServer'.");
        RuleFor(x => x.ConnectionString).MaximumLength(2000).When(x => !string.IsNullOrEmpty(x.ConnectionString));
        RuleFor(x => x.ExpectedVersion).GreaterThan(0);
    }
}

public sealed class UpdateDataConnectionCommandHandler(
    IDataConnectionRepository connectionRepository,
    ISecretEncryptor secretEncryptor,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<UpdateDataConnectionCommand, DataConnectionDto>
{
    public async Task<DataConnectionDto> Handle(UpdateDataConnectionCommand request, CancellationToken cancellationToken)
    {
        var connectionId = (DataConnectionId)request.ConnectionId;
        var connection = await connectionRepository.FindByIdAsync(connectionId, cancellationToken)
            ?? throw NotFoundException.For<DataConnection>(request.ConnectionId);

        var trimmedName = request.Name.Trim();
        if (await connectionRepository.ExistsByNameAsync(trimmedName, connectionId, cancellationToken))
        {
            throw new ConflictException($"A data connection named '{trimmedName}' already exists.");
        }

        if (!Enum.TryParse<DatabaseProvider>(request.Provider, ignoreCase: true, out var provider)
            || provider == DatabaseProvider.None)
        {
            throw DomainValidationException.InvalidFormat(nameof(request.Provider), request.Provider);
        }

        var encrypted = string.IsNullOrWhiteSpace(request.ConnectionString)
            ? null
            : secretEncryptor.Encrypt(request.ConnectionString.Trim());

        connection.Update(
            new DataConnectionUpdateInput
            {
                Name = trimmedName,
                Provider = provider,
                EncryptedConnectionString = encrypted,
                IsActive = request.IsActive,
                ExpectedVersion = request.ExpectedVersion,
            },
            timeProvider.GetUtcNow());

        await unitOfWork.CommitAsync(cancellationToken);
        return connection.ToDto();
    }
}
