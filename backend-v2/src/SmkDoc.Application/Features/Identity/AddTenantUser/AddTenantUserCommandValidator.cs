using FluentValidation;

namespace SmkDoc.Application.Features.Identity.AddTenantUser;

public sealed class AddTenantUserCommandValidator : AbstractValidator<AddTenantUserCommand>
{
    public AddTenantUserCommandValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(254);
        RuleFor(x => x.TenantRole).Must(r =>
            string.Equals(r, "Admin", StringComparison.OrdinalIgnoreCase)
            || string.Equals(r, "Author", StringComparison.OrdinalIgnoreCase)
            || string.Equals(r, "Viewer", StringComparison.OrdinalIgnoreCase))
            .WithMessage("TenantRole must be 'Admin', 'Author', or 'Viewer'.");
        RuleFor(x => x.InitialPassword).MinimumLength(12).When(x => !string.IsNullOrEmpty(x.InitialPassword));
        RuleFor(x => x.DisplayName).MaximumLength(150).When(x => !string.IsNullOrEmpty(x.DisplayName));
    }
}
