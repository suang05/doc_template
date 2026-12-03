using MediatR;

namespace SmkDoc.Application.Features.Authoring.DeleteTemplate;

public sealed record DeleteTemplateCommand(Guid TemplateId) : IRequest<Unit>;
