using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Application.Features.Authoring.CreateTemplate;

public sealed class CreateTemplateCommandHandler(
    ITenantContext tenantContext,
    ITemplateRepository templateRepository,
    ITemplateAuthoringPolicy authoringPolicy,
    ITemplateAssetIngestor assetIngestor,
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

        var activeCount = await templateRepository.CountActiveAsync(cancellationToken);
        await authoringPolicy.EnsureTemplateQuotaAvailableAsync(tenantId.Value, activeCount, cancellationToken);

        var templateId = TemplateId.New();
        var versionId = Guid.CreateVersion7();
        var stored = await assetIngestor.ScanHashAndUploadAsync(
            new TemplateAssetUploadInput
            {
                TenantId = tenantId.Value,
                TemplateId = templateId.Value,
                VersionId = versionId,
                FileName = request.FileName,
                FileContent = request.FileContent,
            },
            cancellationToken);

        return await CommitOrCompensateAsync(
            new CommitInput
            {
                TenantId = tenantId,
                TemplateId = templateId,
                VersionId = versionId,
                Slug = slug,
                Request = request,
                Stored = stored,
            },
            cancellationToken);
    }

    private async Task<TemplateDto> CommitOrCompensateAsync(CommitInput input, CancellationToken ct)
    {
        try
        {
            var entity = Template.CreateWithId(
                input.TemplateId,
                new TemplateCreationInput
                {
                    TenantId = input.TenantId,
                    Slug = input.Slug,
                    Name = input.Request.Name,
                    Category = input.Request.Category,
                    InitialVersion = new TemplateVersionCreationInput
                    {
                        VersionId = input.VersionId,
                        Format = input.Stored.Format,
                        StorageKey = input.Stored.StorageKey,
                        Sha256 = Sha256Hash.Create(input.Stored.Sha256Hex),
                        VariableSchemaJson = string.IsNullOrWhiteSpace(input.Request.VariableSchemaJson)
                            ? input.Stored.SuggestedVariableSchemaJson
                            : input.Request.VariableSchemaJson,
                    },
                },
                input.Stored.UploadedAt);

            templateRepository.Add(entity);
            await unitOfWork.CommitAsync(ct);
            return entity.ToDto();
        }
        catch
        {
            await assetIngestor.TryDeleteOrphanAsync(input.Stored.StorageKey, CancellationToken.None);
            throw;
        }
    }

    private sealed record CommitInput
    {
        public required TenantId TenantId { get; init; }

        public required TemplateId TemplateId { get; init; }

        public required Guid VersionId { get; init; }

        public required TemplateSlug Slug { get; init; }

        public required CreateTemplateCommand Request { get; init; }

        public required StoredTemplateAsset Stored { get; init; }
    }
}
