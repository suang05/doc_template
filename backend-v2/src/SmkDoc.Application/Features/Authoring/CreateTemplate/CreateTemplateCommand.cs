using FluentValidation;
using MediatR;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Application.Features.Authoring.CreateTemplate;

public sealed record CreateTemplateCommand : IRequest<TemplateDto>
{
    public required string Slug { get; init; }

    public required string Name { get; init; }

    public string? Category { get; init; }

    public required string FileName { get; init; }

    public required Stream FileContent { get; init; }

    public string? VariableSchemaJson { get; init; }

    public RenderProfileDto? RenderProfile { get; init; }

    public IReadOnlyList<DatasetBindingDto>? DatasetBindings { get; init; }
}

public sealed class CreateTemplateCommandValidator : AbstractValidator<CreateTemplateCommand>
{
    public CreateTemplateCommandValidator()
    {
        RuleFor(x => x.Slug).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Category).MaximumLength(100).When(x => !string.IsNullOrEmpty(x.Category));
        RuleFor(x => x.FileName).NotEmpty().MaximumLength(255);
        RuleFor(x => x.FileContent).NotNull();
    }
}

public sealed class CreateTemplateCommandHandler(
    ITenantContext tenantContext,
    ITemplateRepository templateRepository,
    ITemplateAssetIngestor assetIngestor,
    IStoragePort storagePort,
    IUnitOfWork unitOfWork) : IRequestHandler<CreateTemplateCommand, TemplateDto>
{
    public async Task<TemplateDto> Handle(CreateTemplateCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var slug = TemplateSlug.Create(request.Slug);

        if (await templateRepository.ExistsBySlugAsync(slug, cancellationToken))
        {
            throw ConflictException.DuplicateSlug(slug.Value);
        }

        var maxTemplates = await templateRepository.GetTenantMaxTemplatesLimitAsync(cancellationToken);
        var activeCount = await templateRepository.CountActiveAsync(cancellationToken);
        if (activeCount >= maxTemplates)
        {
            throw new ForbiddenException(
                $"Tenant template quota exceeded ({activeCount}/{maxTemplates}).",
                ErrorCodes.QuotaExceeded);
        }

        await using var ingested = await assetIngestor.InspectAndSpoolAsync(
            request.FileContent,
            request.FileName,
            expectedFormat: null,
            cancellationToken);

        var templateId = TemplateId.New();
        var storageKey = StorageObjectKeys.TemplateSource(tenantId.Value, templateId.Value, 1, ingested.FileExtension);
        await storagePort.UploadAsync(storageKey, ingested.SpoolStream, ingested.ContentType, cancellationToken);

        try
        {
            var bindings = request.DatasetBindings?
                .Select(b => DatasetBinding.Create(b.Alias, b.ParameterMap))
                .ToList();

            var entity = Template.CreateWithId(
                templateId,
                new TemplateCreationInput
                {
                    TenantId = tenantId,
                    Slug = slug,
                    Name = request.Name,
                    Category = request.Category,
                    InitialVersion = new TemplateVersionCreationInput
                    {
                        Format = ingested.Format,
                        StorageKey = storageKey,
                        Sha256 = Sha256Hash.Create(ingested.Sha256Hex),
                        VariableSchemaJson = string.IsNullOrWhiteSpace(request.VariableSchemaJson)
                            ? ingested.SuggestedVariableSchemaJson
                            : request.VariableSchemaJson,
                        RenderProfile = request.RenderProfile?.ToDomain(),
                        DatasetBindings = bindings,
                    },
                },
                ingested.IngestedAt);

            templateRepository.Add(entity);
            await unitOfWork.CommitAsync(cancellationToken);
            return entity.ToDto();
        }
        catch
        {
            await DeleteStorageObjectBestEffortAsync(storageKey);
            throw;
        }
    }

    private async Task DeleteStorageObjectBestEffortAsync(string storageKey)
    {
        try
        {
            await storagePort.DeleteAsync(storageKey, CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            // Best-effort cleanup never masks the original DB commit exception.
        }
        catch (IOException)
        {
            // Best-effort cleanup never masks the original DB commit exception.
        }
        catch (ExternalServiceException)
        {
            // Best-effort cleanup never masks the original DB commit exception.
        }
    }
}
