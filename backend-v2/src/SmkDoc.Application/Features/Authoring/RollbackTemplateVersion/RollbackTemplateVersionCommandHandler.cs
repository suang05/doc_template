using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Application.Features.Authoring.RollbackTemplateVersion;

public sealed class RollbackTemplateVersionCommandHandler(
    ITemplateRepository templateRepository,
    IAuthoringCacheInvalidator cacheInvalidator,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<RollbackTemplateVersionCommand, TemplateDto>
{
    public async Task<TemplateDto> Handle(RollbackTemplateVersionCommand request, CancellationToken cancellationToken)
    {
        var entity = await templateRepository.FindByIdWithVersionsAsync((TemplateId)request.TemplateId, cancellationToken)
            ?? throw NotFoundException.For<Template>(request.TemplateId);

        entity.RollbackToVersion(request.TargetVersionNumber, request.ExpectedVersion, timeProvider.GetUtcNow());
        await unitOfWork.CommitAsync(cancellationToken);
        await cacheInvalidator.InvalidateTemplateAsync(entity.TenantId.Value, entity.Slug.Value, cancellationToken);
        return entity.ToDto();
    }
}
