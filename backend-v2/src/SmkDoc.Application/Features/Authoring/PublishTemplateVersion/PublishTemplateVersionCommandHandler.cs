using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Application.Features.Authoring.PublishTemplateVersion;

public sealed class PublishTemplateVersionCommandHandler(
    ITemplateRepository templateRepository,
    ITemplateAssetIngestor assetIngestor,
    IAuthoringCacheInvalidator cacheInvalidator,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<PublishTemplateVersionCommand, TemplateDto>
{
    public async Task<TemplateDto> Handle(PublishTemplateVersionCommand request, CancellationToken cancellationToken)
    {
        var entity = await templateRepository.FindByIdWithVersionsAsync((TemplateId)request.TemplateId, cancellationToken)
            ?? throw NotFoundException.For<Template>(request.TemplateId);

        entity.EnsureVersionMatches(request.ExpectedVersion);
        var targetVersion = entity.Versions.SingleOrDefault(v => v.VersionNumber == request.VersionNumber)
            ?? throw NotFoundException.For<TemplateVersion>(request.VersionNumber);

        await assetIngestor.AuditStoredTemplateAsync(targetVersion.ToPublishAuditInput(), cancellationToken);
        entity.PublishVersion(request.VersionNumber, request.ExpectedVersion, timeProvider.GetUtcNow());
        await unitOfWork.CommitAsync(cancellationToken);
        await cacheInvalidator.InvalidateTemplateAsync(entity.TenantId.Value, entity.Slug.Value, cancellationToken);
        return entity.ToDto();
    }
}
