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
        var bindings = await authoringPolicy.ParseAndVerifyBindingsAsync(request.DatasetBindings, cancellationToken);

        var templateId = TemplateId.New();
        var stored = await assetIngestor.ScanHashAndUploadAsync(
            new TemplateAssetUploadInput
            {
                TenantId = tenantId.Value,
                TemplateId = templateId.Value,
                VersionNumber = 1,
                FileName = request.FileName,
                FileContent = request.FileContent,
            },
            cancellationToken);

        try
        {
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
                        Format = stored.Format,
                        StorageKey = stored.StorageKey,
                        Sha256 = Sha256Hash.Create(stored.Sha256Hex),
                        VariableSchemaJson = string.IsNullOrWhiteSpace(request.VariableSchemaJson)
                            ? stored.SuggestedVariableSchemaJson
                            : request.VariableSchemaJson,
                        RenderProfile = request.RenderProfile?.ToDomain(),
                        DatasetBindings = bindings,
                    },
                },
                stored.UploadedAt);

            templateRepository.Add(entity);
            await unitOfWork.CommitAsync(cancellationToken);
            return entity.ToDto();
        }
        catch
        {
            await assetIngestor.TryDeleteOrphanAsync(stored.StorageKey, CancellationToken.None);
            throw;
        }
    }
}
