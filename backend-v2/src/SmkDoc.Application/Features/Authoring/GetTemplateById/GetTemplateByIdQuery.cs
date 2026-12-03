using MediatR;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.GetTemplateById;

public sealed record GetTemplateByIdQuery(Guid TemplateId) : IRequest<TemplateDto>;
