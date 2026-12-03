using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Application.Features.Authoring.DeleteTemplate;

public sealed record DeleteTemplateCommand(Guid TemplateId) : IRequest<Unit>;

public sealed class DeleteTemplateCommandHandler(
    ITemplateRepository templateRepository,
    IAuthoringCacheInvalidator cacheInvalidator,
    IUnitOfWork unitOfWork) : IRequestHandler<DeleteTemplateCommand, Unit>
{
    public async Task<Unit> Handle(DeleteTemplateCommand request, CancellationToken cancellationToken)
    {
        var entity = await templateRepository.FindByIdWithVersionsAsync((TemplateId)request.TemplateId, cancellationToken)
            ?? throw NotFoundException.For<Template>(request.TemplateId);

        var tenantId = entity.TenantId.Value;
        var slug = entity.Slug.Value;

        templateRepository.Remove(entity);
        await unitOfWork.CommitAsync(cancellationToken);
        await cacheInvalidator.InvalidateTemplateAsync(tenantId, slug, cancellationToken);
        return Unit.Value;
    }
}
