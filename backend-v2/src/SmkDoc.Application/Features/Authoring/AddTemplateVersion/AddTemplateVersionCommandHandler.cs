using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Application.Features.Authoring.AddTemplateVersion;

public sealed class AddTemplateVersionCommandHandler(
    ITenantContext tenantContext,
    ITemplateRepository templateRepository,
    ITemplateAuthoringPolicy authoringPolicy,
    ITemplateAssetIngestor assetIngestor,
    IUnitOfWork unitOfWork) : IRequestHandler<AddTemplateVersionCommand, TemplateVersionDto>
{
    public async Task<TemplateVersionDto> Handle(AddTemplateVersionCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var entity = await templateRepository.FindByIdWithVersionsAsync((TemplateId)request.TemplateId, cancellationToken)
            ?? throw NotFoundException.For<Template>(request.TemplateId);

        var bindings = await authoringPolicy.ParseAndVerifyBindingsAsync(request.DatasetBindings, cancellationToken);
        var nextVersion = entity.Versions.Count == 0 ? 1 : entity.Versions.Max(v => v.VersionNumber) + 1;

        var stored = await assetIngestor.ScanHashAndUploadAsync(
            new TemplateAssetUploadInput
            {
                TenantId = tenantId.Value,
                TemplateId = entity.Id.Value,
                VersionNumber = nextVersion,
                FileName = request.FileName,
                FileContent = request.FileContent,
            },
            cancellationToken);

        try
        {
            var draft = entity.AddDraftVersion(
                new TemplateVersionCreationInput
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
                stored.UploadedAt);

            await unitOfWork.CommitAsync(cancellationToken);
            return draft.ToDto();
        }
        catch
        {
            await assetIngestor.TryDeleteOrphanAsync(stored.StorageKey, CancellationToken.None);
            throw;
        }
    }
}
