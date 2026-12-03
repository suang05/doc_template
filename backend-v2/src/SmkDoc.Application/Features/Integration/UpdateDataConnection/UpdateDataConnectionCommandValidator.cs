using FluentValidation;
using SmkDoc.Domain.Integration;

namespace SmkDoc.Application.Features.Integration.UpdateDataConnection;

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
