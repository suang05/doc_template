using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Application.Features.Authoring.UpdateTemplate;

public sealed class UpdateTemplateCommandHandler(
    ITemplateRepository templateRepository,
    ITemplateAuthoringPolicy authoringPolicy,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider) : IRequestHandler<UpdateTemplateCommand, TemplateDto>
{
    public async Task<TemplateDto> Handle(UpdateTemplateCommand request, CancellationToken cancellationToken)
    {
        var entity = await templateRepository.FindByIdWithVersionsAsync((TemplateId)request.TemplateId, cancellationToken)
            ?? throw NotFoundException.For<Template>(request.TemplateId);

        entity.EnsureVersionMatches(request.ExpectedVersion);
        var bindings = await authoringPolicy.ParseAndVerifyBindingsAsync(request.DatasetBindings, cancellationToken);

        entity.Update(
            new TemplateUpdateInput
            {
                Name = request.Name,
                Category = request.Category,
                DraftVersionNumber = request.DraftVersionNumber,
                VariableSchemaJson = request.VariableSchemaJson,
                RenderProfile = request.RenderProfile?.ToDomain(),
                DatasetBindings = bindings,
                ExpectedVersion = request.ExpectedVersion,
            },
            timeProvider.GetUtcNow());

        await unitOfWork.CommitAsync(cancellationToken);
        return entity.ToDto();
    }
}
