using FluentValidation;
using MediatR;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Application.Features.Authoring.CommitStagedTemplate;

public sealed record CommitStagedTemplateCommand : IRequest<TemplateDto>
{
    public required Guid StagedId { get; init; }

    public Guid? TargetTemplateId { get; init; }

    public string? Slug { get; init; }

    public string? Name { get; init; }

    public string? Category { get; init; }

    public string? VariableSchemaJson { get; init; }

    public RenderProfileDto? RenderProfile { get; init; }

    public IReadOnlyList<DatasetBindingDto>? DatasetBindings { get; init; }
}

public sealed class CommitStagedTemplateCommandValidator : AbstractValidator<CommitStagedTemplateCommand>
{
    public CommitStagedTemplateCommandValidator()
    {
        RuleFor(x => x.StagedId).NotEmpty();
        When(x => x.TargetTemplateId is null, () =>
        {
            RuleFor(x => x.Slug).NotEmpty().MaximumLength(100);
            RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        });
        RuleFor(x => x.Category).MaximumLength(100).When(x => !string.IsNullOrEmpty(x.Category));
    }
}

public sealed class CommitStagedTemplateCommandHandler(
    ITenantContext tenantContext,
    ITemplateRepository templateRepository,
    IStagedTemplateStore stagedStore,
    IStoragePort storagePort,
    IUnitOfWork unitOfWork) : IRequestHandler<CommitStagedTemplateCommand, TemplateDto>
{
    public async Task<TemplateDto> Handle(CommitStagedTemplateCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var staged = await stagedStore.GetAsync(tenantId.Value, request.StagedId, cancellationToken)
            ?? throw new ResourceNotFoundException($"Staged template '{request.StagedId}' was not found or has expired.");

        if (!Enum.TryParse<TemplateFormat>(staged.Format, ignoreCase: true, out var format) || format == TemplateFormat.None)
        {
            throw DomainValidationException.InvalidFormat(nameof(staged.Format), staged.Format);
        }

        return request.TargetTemplateId is { } existingTemplateId
            ? await CommitAsNewVersionAsync(existingTemplateId, staged, format, request, cancellationToken)
            : await CommitAsNewTemplateAsync(tenantId, staged, format, request, cancellationToken);
    }

    private async Task<TemplateDto> CommitAsNewTemplateAsync(
        TenantId tenantId,
        StagedTemplateRecord staged,
        TemplateFormat format,
        CommitStagedTemplateCommand request,
        CancellationToken ct)
    {
        var slug = TemplateSlug.Create(request.Slug);
        if (await templateRepository.ExistsBySlugAsync(slug, ct))
        {
            throw ConflictException.DuplicateSlug(slug.Value);
        }

        var maxTemplates = await templateRepository.GetTenantMaxTemplatesLimitAsync(ct);
        var activeCount = await templateRepository.CountActiveAsync(ct);
        if (activeCount >= maxTemplates)
        {
            throw new ForbiddenException(
                $"Tenant template quota exceeded ({activeCount}/{maxTemplates}).",
                ErrorCodes.QuotaExceeded);
        }

        var templateId = TemplateId.New();
        var permanentKey = StorageObjectKeys.TemplateSource(tenantId.Value, templateId.Value, 1, staged.FileExtension);
        await CopyStagedBlobAsync(staged, permanentKey, ct);

        try
        {
            var entity = Template.CreateWithId(
                templateId,
                new TemplateCreationInput
                {
                    TenantId = tenantId,
                    Slug = slug,
                    Name = request.Name ?? string.Empty,
                    Category = request.Category,
                    InitialVersion = BuildVersionInput(staged, format, permanentKey, request),
                },
                stagedStore.UtcNow);

            templateRepository.Add(entity);
            await unitOfWork.CommitAsync(ct);
            await CleanupStagedBestEffortAsync(tenantId.Value, staged);
            return entity.ToDto();
        }
        catch
        {
            await DeleteBestEffortAsync(permanentKey);
            throw;
        }
    }

    private async Task<TemplateDto> CommitAsNewVersionAsync(
        Guid targetTemplateId,
        StagedTemplateRecord staged,
        TemplateFormat format,
        CommitStagedTemplateCommand request,
        CancellationToken ct)
    {
        var entity = await templateRepository.FindByIdWithVersionsAsync((TemplateId)targetTemplateId, ct)
            ?? throw NotFoundException.For<Template>(targetTemplateId);

        var nextVersion = entity.Versions.Count == 0 ? 1 : entity.Versions.Max(v => v.VersionNumber) + 1;
        var permanentKey = StorageObjectKeys.TemplateSource(entity.TenantId.Value, entity.Id.Value, nextVersion, staged.FileExtension);
        await CopyStagedBlobAsync(staged, permanentKey, ct);

        try
        {
            entity.AddDraftVersion(BuildVersionInput(staged, format, permanentKey, request), stagedStore.UtcNow);
            await unitOfWork.CommitAsync(ct);
            await CleanupStagedBestEffortAsync(entity.TenantId.Value, staged);
            return entity.ToDto();
        }
        catch
        {
            await DeleteBestEffortAsync(permanentKey);
            throw;
        }
    }

    private async Task CopyStagedBlobAsync(StagedTemplateRecord staged, string permanentKey, CancellationToken ct)
    {
        await using var sourceStream = await storagePort.DownloadAsync(staged.TempStorageKey, ct);
        await storagePort.UploadAsync(permanentKey, sourceStream, staged.ContentType, ct);
    }

    private async Task CleanupStagedBestEffortAsync(Guid tenantId, StagedTemplateRecord staged)
    {
        try
        {
            await stagedStore.DeleteAsync(tenantId, staged.StagedId, CancellationToken.None);
        }
        catch (ExternalServiceException)
        {
            // Staged Redis key will expire via sliding TTL if Redis blips after DB commit.
        }

        await DeleteBestEffortAsync(staged.TempStorageKey);
    }

    private async Task DeleteBestEffortAsync(string key)
    {
        try
        {
            await storagePort.DeleteAsync(key, CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            // Best-effort cleanup never masks primary outcome.
        }
        catch (IOException)
        {
            // Best-effort cleanup never masks primary outcome.
        }
        catch (ExternalServiceException)
        {
            // Best-effort cleanup never masks primary outcome.
        }
    }

    private static TemplateVersionCreationInput BuildVersionInput(
        StagedTemplateRecord staged,
        TemplateFormat format,
        string permanentKey,
        CommitStagedTemplateCommand request) =>
        new()
        {
            Format = format,
            StorageKey = permanentKey,
            Sha256 = Sha256Hash.Create(staged.Sha256Hex),
            VariableSchemaJson = string.IsNullOrWhiteSpace(request.VariableSchemaJson)
                ? staged.SuggestedVariableSchema
                : request.VariableSchemaJson,
            RenderProfile = request.RenderProfile?.ToDomain(),
            DatasetBindings = request.DatasetBindings?
                .Select(b => DatasetBinding.Create(b.Alias, b.ParameterMap))
                .ToList(),
        };
}
