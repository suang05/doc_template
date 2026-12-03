using FluentValidation;

namespace SmkDoc.Application.Features.Integration.UpdateDataset;

public sealed class UpdateDatasetCommandValidator : AbstractValidator<UpdateDatasetCommand>
{
    public UpdateDatasetCommandValidator()
    {
        RuleFor(x => x.DatasetId).NotEmpty();
        RuleFor(x => x.DataConnectionId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(160);
        RuleFor(x => x.SqlQueryTemplate).NotEmpty().MaximumLength(32_000);
        RuleFor(x => x.CacheTtlSeconds).InclusiveBetween(0, 86_400);
        RuleFor(x => x.ExpectedVersion).GreaterThan(0);
    }
}
