using MediatR;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.GetStagedTemplate;

public sealed record GetStagedTemplateQuery(Guid StagedId) : IRequest<StagedTemplateDto>;
