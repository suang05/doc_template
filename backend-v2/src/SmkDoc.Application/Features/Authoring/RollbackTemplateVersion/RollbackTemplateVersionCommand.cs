using FluentValidation;
using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Application.Features.Authoring.RollbackTemplateVersion;

public sealed record RollbackTemplateVersionCommand(
    Guid TemplateId,
    int TargetVersionNumber,
    long ExpectedVersion) : IRequest<TemplateDto>;

public sealed class RollbackTemplateVersionCommandValidator : AbstractValidator<RollbackTemplateVersionCommand>
{
    public RollbackTemplateVersionCommandValidator()
    {
        RuleFor(x => x.TemplateId).NotEmpty();
        RuleFor(x => x.TargetVersionNumber).GreaterThan(0);
        RuleFor(x => x.ExpectedVersion).GreaterThan(0);
    }
}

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
