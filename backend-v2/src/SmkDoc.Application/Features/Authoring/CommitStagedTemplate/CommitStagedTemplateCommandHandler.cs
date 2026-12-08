using MediatR;
using SmkDoc.Application.Common.Exceptions;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Application.Features.Authoring.CommitStagedTemplate;

public sealed class CommitStagedTemplateCommandHandler(
    ITenantContext tenantContext,
    ITemplateRepository templateRepository,
    ITemplateAuthoringPolicy authoringPolicy,
    ITemplateAssetIngestor assetIngestor,
    IUnitOfWork unitOfWork) : IRequestHandler<CommitStagedTemplateCommand, TemplateDto>
{
    public async Task<TemplateDto> Handle(CommitStagedTemplateCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var staged = await assetIngestor.GetStagedAsync(tenantId.Value, request.StagedId, cancellationToken)
            ?? throw new ResourceNotFoundException($"Staged template '{request.StagedId}' was not found or has expired.");

        if (!Enum.TryParse<TemplateFormat>(staged.Format, ignoreCase: true, out var format) || format == TemplateFormat.None)
        {
            throw DomainValidationException.InvalidFormat(nameof(staged.Format), staged.Format);
        }

        var bindings = await authoringPolicy.ParseAndVerifyBindingsAsync(request.DatasetBindings, cancellationToken);
        var ctx = new CommitContext(tenantId, staged, format, request, bindings);

        return request.TargetTemplateId is { } targetId
            ? await CommitVersionAsync(targetId, ctx, cancellationToken)
            : await CommitNewTemplateAsync(ctx, cancellationToken);
    }

    private async Task<TemplateDto> CommitNewTemplateAsync(CommitContext ctx, CancellationToken ct)
    {
        var slug = TemplateSlug.Create(ctx.Request.Slug);
        if (await templateRepository.ExistsBySlugAsync(slug, ct))
        {
            throw ConflictException.DuplicateSlug(slug.Value);
        }

        var activeCount = await templateRepository.CountActiveAsync(ct);
        await authoringPolicy.EnsureTemplateQuotaAvailableAsync(ctx.TenantId.Value, activeCount, ct);

        var templateId = TemplateId.New();
        var versionId = Guid.CreateVersion7();
        var permanentKey = await assetIngestor.PromoteStagedAsync(ctx.Staged, templateId.Value, versionId, ct);
        try
        {
            var entity = Template.CreateWithId(
                templateId,
                new TemplateCreationInput
                {
                    TenantId = ctx.TenantId,
                    Slug = slug,
                    Name = ctx.Request.Name ?? string.Empty,
                    Category = ctx.Request.Category,
                    InitialVersion = BuildVersionInput(ctx, versionId, permanentKey),
                },
                assetIngestor.UtcNow);

            templateRepository.Add(entity);
            await unitOfWork.CommitAsync(ct);
            await assetIngestor.TryCleanupStagedAsync(ctx.TenantId.Value, ctx.Staged, CancellationToken.None);
            return entity.ToDto();
        }
        catch
        {
            await assetIngestor.TryDeleteOrphanAsync(permanentKey, CancellationToken.None);
            throw;
        }
    }

    private async Task<TemplateDto> CommitVersionAsync(Guid targetTemplateId, CommitContext ctx, CancellationToken ct)
    {
        var entity = await templateRepository.FindByIdWithVersionsAsync((TemplateId)targetTemplateId, ct)
            ?? throw NotFoundException.For<Template>(targetTemplateId);
        entity.EnsureActive();

        var versionId = Guid.CreateVersion7();
        var permanentKey = await assetIngestor.PromoteStagedAsync(ctx.Staged, entity.Id.Value, versionId, ct);
        try
        {
            entity.AddDraftVersion(BuildVersionInput(ctx, versionId, permanentKey), assetIngestor.UtcNow);
            await unitOfWork.CommitAsync(ct);
            await assetIngestor.TryCleanupStagedAsync(entity.TenantId.Value, ctx.Staged, CancellationToken.None);
            return entity.ToDto();
        }
        catch
        {
            await assetIngestor.TryDeleteOrphanAsync(permanentKey, CancellationToken.None);
            throw;
        }
    }

    private static TemplateVersionCreationInput BuildVersionInput(CommitContext ctx, Guid versionId, string permanentKey) =>
        new()
        {
            VersionId = versionId,
            Format = ctx.Format,
            StorageKey = permanentKey,
            Sha256 = Sha256Hash.Create(ctx.Staged.Sha256Hex),
            VariableSchemaJson = string.IsNullOrWhiteSpace(ctx.Request.VariableSchemaJson)
                ? ctx.Staged.SuggestedVariableSchema
                : ctx.Request.VariableSchemaJson,
            RenderProfile = ctx.Request.RenderProfile?.ToDomain(),
            DatasetBindings = ctx.Bindings,
        };

    private sealed record CommitContext(
        TenantId TenantId,
        StagedTemplateRecord Staged,
        TemplateFormat Format,
        CommitStagedTemplateCommand Request,
        IReadOnlyList<DatasetBinding>? Bindings);
}
