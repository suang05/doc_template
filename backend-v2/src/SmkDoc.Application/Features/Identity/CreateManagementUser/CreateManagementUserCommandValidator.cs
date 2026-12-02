using FluentValidation;

namespace SmkDoc.Application.Features.Identity.CreateManagementUser;

public sealed class CreateManagementUserCommandValidator : AbstractValidator<CreateManagementUserCommand>
{
    public CreateManagementUserCommandValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(254);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(12).MaximumLength(200);
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(150);
        RuleFor(x => x.SystemRole).Must(r =>
            string.Equals(r, "User", StringComparison.OrdinalIgnoreCase)
            || string.Equals(r, "SuperAdmin", StringComparison.OrdinalIgnoreCase))
            .WithMessage("SystemRole must be 'User' or 'SuperAdmin'.");
    }
}
