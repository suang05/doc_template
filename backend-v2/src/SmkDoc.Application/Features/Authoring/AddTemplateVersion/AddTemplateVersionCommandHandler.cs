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
    ITemplateAssetIngestor assetIngestor,
    IUnitOfWork unitOfWork) : IRequestHandler<AddTemplateVersionCommand, TemplateVersionDto>
{
    public async Task<TemplateVersionDto> Handle(AddTemplateVersionCommand request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.GetRequiredTenantId();
        var entity = await templateRepository.FindByIdWithVersionsAsync((TemplateId)request.TemplateId, cancellationToken)
            ?? throw NotFoundException.For<Template>(request.TemplateId);

        entity.EnsureVersionMatches(request.ExpectedVersion);
        var versionId = Guid.CreateVersion7();
        var stored = await assetIngestor.ScanHashAndUploadAsync(
            new TemplateAssetUploadInput
            {
                TenantId = tenantId.Value,
                TemplateId = entity.Id.Value,
                VersionId = versionId,
                FileName = request.FileName,
                FileContent = request.FileContent,
            },
            cancellationToken);

        return await CommitOrCompensateAsync(entity, versionId, request, stored, cancellationToken);
    }

    private async Task<TemplateVersionDto> CommitOrCompensateAsync(
        Template entity,
        Guid versionId,
        AddTemplateVersionCommand request,
        StoredTemplateAsset stored,
        CancellationToken ct)
    {
        try
        {
            var draft = entity.AddDraftVersion(
                new TemplateVersionCreationInput
                {
                    VersionId = versionId,
                    Format = stored.Format,
                    StorageKey = stored.StorageKey,
                    Sha256 = Sha256Hash.Create(stored.Sha256Hex),
                    VariableSchemaJson = string.IsNullOrWhiteSpace(request.VariableSchemaJson)
                        ? stored.SuggestedVariableSchemaJson
                        : request.VariableSchemaJson,
                },
                request.ExpectedVersion,
                stored.UploadedAt);

            await unitOfWork.CommitAsync(ct);
            return draft.ToDto();
        }
        catch
        {
            await assetIngestor.TryDeleteOrphanAsync(stored.StorageKey, CancellationToken.None);
            throw;
        }
    }
}
