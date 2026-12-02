using FluentValidation;

namespace SmkDoc.Application.Features.Identity.CreateApiKey;

public sealed class CreateApiKeyCommandValidator : AbstractValidator<CreateApiKeyCommand>
{
    public CreateApiKeyCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Scope).Must(s =>
            string.Equals(s, "ReadOnly", StringComparison.OrdinalIgnoreCase)
            || string.Equals(s, "ReadWrite", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Scope must be 'ReadOnly' or 'ReadWrite'.");
    }
}
