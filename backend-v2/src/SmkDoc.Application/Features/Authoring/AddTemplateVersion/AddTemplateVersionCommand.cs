using FluentValidation;
using MediatR;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Application.Features.Authoring.AddTemplateVersion;

public sealed record AddTemplateVersionCommand : IRequest<TemplateVersionDto>
{
    public required Guid TemplateId { get; init; }

    public required string FileName { get; init; }

    public required Stream FileContent { get; init; }

    public string? VariableSchemaJson { get; init; }

    public RenderProfileDto? RenderProfile { get; init; }

    public IReadOnlyList<DatasetBindingDto>? DatasetBindings { get; init; }
}

public sealed class AddTemplateVersionCommandValidator : AbstractValidator<AddTemplateVersionCommand>
{
    public AddTemplateVersionCommandValidator()
    {
        RuleFor(x => x.TemplateId).NotEmpty();
        RuleFor(x => x.FileName).NotEmpty().MaximumLength(255);
        RuleFor(x => x.FileContent).NotNull();
    }
}

public sealed class AddTemplateVersionCommandHandler(
    ITenantContext tenantContext,
    ITemplateRepository templateRepository,
    ITemplateAssetIngestor assetIngestor,
    IStoragePort storagePort,
    IUnitOfWork unitOfWork) : IRequestHandler<AddTemplateVersionCommand, TemplateVersionDto>
{
    public async Task<TemplateVersionDto> Handle(AddTemplateVersionCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var entity = await templateRepository.FindByIdWithVersionsAsync((TemplateId)request.TemplateId, cancellationToken)
            ?? throw NotFoundException.For<Template>(request.TemplateId);

        var nextVersionNumber = entity.Versions.Count == 0
            ? 1
            : entity.Versions.Max(v => v.VersionNumber) + 1;

        await using var ingested = await assetIngestor.InspectAndSpoolAsync(
            request.FileContent,
            request.FileName,
            expectedFormat: null,
            cancellationToken);

        var storageKey = StorageObjectKeys.TemplateSource(
            tenantId.Value,
            entity.Id.Value,
            nextVersionNumber,
            ingested.FileExtension);

        await storagePort.UploadAsync(storageKey, ingested.SpoolStream, ingested.ContentType, cancellationToken);

        try
        {
            var bindings = request.DatasetBindings?
                .Select(b => DatasetBinding.Create(b.Alias, b.ParameterMap))
                .ToList();

            var draft = entity.AddDraftVersion(
                new TemplateVersionCreationInput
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
                ingested.IngestedAt);

            await unitOfWork.CommitAsync(cancellationToken);
            return draft.ToDto();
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
