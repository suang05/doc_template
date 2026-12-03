using FluentValidation;
using SmkDoc.Domain.Integration;

namespace SmkDoc.Application.Features.Integration.CreateDataConnection;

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
