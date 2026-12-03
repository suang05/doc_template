using FluentValidation;

namespace SmkDoc.Application.Features.Integration.CreateDataset;

public sealed class CreateDatasetCommandValidator : AbstractValidator<CreateDatasetCommand>
{
    public CreateDatasetCommandValidator()
    {
        RuleFor(x => x.DataConnectionId).NotEmpty();
        RuleFor(x => x.Alias).NotEmpty().MaximumLength(64);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(160);
        RuleFor(x => x.SqlQueryTemplate).NotEmpty().MaximumLength(32_000);
        RuleFor(x => x.CacheTtlSeconds).InclusiveBetween(0, 86_400);
    }
}
