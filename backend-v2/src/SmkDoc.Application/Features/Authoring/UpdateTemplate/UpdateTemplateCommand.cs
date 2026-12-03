using FluentValidation;
using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Application.Features.Authoring.UpdateTemplate;

public sealed record UpdateTemplateCommand : IRequest<TemplateDto>
{
    public required Guid TemplateId { get; init; }

    public required string Name { get; init; }

    public string? Category { get; init; }

    public int? DraftVersionNumber { get; init; }

    public string? VariableSchemaJson { get; init; }

    public RenderProfileDto? RenderProfile { get; init; }

    public IReadOnlyList<DatasetBindingDto>? DatasetBindings { get; init; }

    public required long ExpectedVersion { get; init; }
}

public sealed class UpdateTemplateCommandValidator : AbstractValidator<UpdateTemplateCommand>
{
    public UpdateTemplateCommandValidator()
    {
        RuleFor(x => x.TemplateId).NotEmpty();
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Category).MaximumLength(100).When(x => !string.IsNullOrEmpty(x.Category));
        RuleFor(x => x.ExpectedVersion).GreaterThan(0);
    }
}

public sealed class UpdateTemplateCommandHandler(
    ITemplateRepository templateRepository,
    IDatasetAliasLookup datasetAliasLookup,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<UpdateTemplateCommand, TemplateDto>
{
    public async Task<TemplateDto> Handle(UpdateTemplateCommand request, CancellationToken cancellationToken)
    {
        var entity = await templateRepository.FindByIdWithVersionsAsync((TemplateId)request.TemplateId, cancellationToken)
            ?? throw NotFoundException.For<Template>(request.TemplateId);

        List<DatasetBinding>? bindings = null;
        if (request.DatasetBindings is not null)
        {
            bindings = [.. request.DatasetBindings.Select(b => DatasetBinding.Create(b.Alias, b.ParameterMap))];
            if (bindings.Count > 0)
            {
                var requestedAliases = bindings.Select(b => b.Alias).ToList();
                var existingAliases = await datasetAliasLookup.GetExistingAliasesAsync(requestedAliases, cancellationToken);
                var missing = requestedAliases.FirstOrDefault(a => !existingAliases.Contains(a));
                if (missing is not null)
                {
                    throw DomainValidationException.InvalidFormat(nameof(request.DatasetBindings), $"Unknown dataset alias '{missing}'.");
                }
            }
        }

        entity.Update(
            new TemplateUpdateInput
            {
                Name = request.Name,
                Category = request.Category,
                DraftVersionNumber = request.DraftVersionNumber,
                VariableSchemaJson = request.VariableSchemaJson,
                RenderProfile = request.RenderProfile?.ToDomain(),
                DatasetBindings = bindings,
                ExpectedVersion = request.ExpectedVersion,
            },
            timeProvider.GetUtcNow());

        await unitOfWork.CommitAsync(cancellationToken);
        return entity.ToDto();
    }
}
