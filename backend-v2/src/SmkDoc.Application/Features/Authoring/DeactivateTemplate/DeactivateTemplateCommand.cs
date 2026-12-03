using MediatR;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.DeactivateTemplate;

public sealed record DeactivateTemplateCommand(Guid TemplateId) : IRequest<TemplateDto>;
