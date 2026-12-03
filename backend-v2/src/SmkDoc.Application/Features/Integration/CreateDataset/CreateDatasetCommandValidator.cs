using FluentValidation;
using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Features.Integration.CreateDataset;

public sealed class CreateDatasetCommandValidator : AbstractValidator<CreateDatasetCommand>
{
    public CreateDatasetCommandValidator()
    {
        RuleFor(x => x.DataConnectionId).NotEmpty();
        RuleFor(x => x.Alias).NotEmpty().MaximumLength(64);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(160);
        RuleFor(x => x.SqlQueryTemplate).NotEmpty().MaximumLength(32_000);
        RuleFor(x => x.ParameterSchemaJson)
            .Must(JsonObjectValidation.IsValidJsonObject)
            .WithMessage("ParameterSchemaJson must be a valid JSON object.")
            .When(x => !string.IsNullOrWhiteSpace(x.ParameterSchemaJson));
        RuleFor(x => x.CacheTtlSeconds).InclusiveBetween(0, 86_400);
    }
}
