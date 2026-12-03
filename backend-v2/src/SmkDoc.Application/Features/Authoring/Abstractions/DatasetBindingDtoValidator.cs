using FluentValidation;

namespace SmkDoc.Application.Features.Authoring.Abstractions;

public sealed class DatasetBindingDtoValidator : AbstractValidator<DatasetBindingDto>
{
    public DatasetBindingDtoValidator()
    {
        RuleFor(x => x.Alias).NotEmpty().MaximumLength(64);
        RuleFor(x => x.ParameterMap).NotNull();
    }
}
