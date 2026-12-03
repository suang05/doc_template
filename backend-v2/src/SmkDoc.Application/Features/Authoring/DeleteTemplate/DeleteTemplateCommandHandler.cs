using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Application.Features.Authoring.DeleteTemplate;

public sealed class DeleteTemplateCommandHandler(
    ITemplateRepository templateRepository,
    ITemplateAssetIngestor assetIngestor,
    IAuthoringCacheInvalidator cacheInvalidator,
    IUnitOfWork unitOfWork) : IRequestHandler<DeleteTemplateCommand, Unit>
{
    public async Task<Unit> Handle(DeleteTemplateCommand request, CancellationToken cancellationToken)
    {
        var entity = await templateRepository.FindByIdWithVersionsAsync((TemplateId)request.TemplateId, cancellationToken)
            ?? throw NotFoundException.For<Template>(request.TemplateId);

        var tenantId = entity.TenantId.Value;
        var slug = entity.Slug.Value;
        var storageKeys = entity.Versions.Select(v => v.StorageKey).ToList();

        templateRepository.Remove(entity);
        await unitOfWork.CommitAsync(cancellationToken);
        await cacheInvalidator.InvalidateTemplateAsync(tenantId, slug, cancellationToken);

        foreach (var storageKey in storageKeys)
        {
            await assetIngestor.TryDeleteOrphanAsync(storageKey, CancellationToken.None);
        }

        return Unit.Value;
    }
}
