using MediatR;

namespace SmkDoc.Application.Features.Authoring.DeleteStagedTemplate;

public sealed record DeleteStagedTemplateCommand(Guid StagedId) : IRequest<Unit>;
