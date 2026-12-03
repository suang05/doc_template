using MediatR;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.StageTemplate;

public sealed record StageTemplateCommand(string FileName, Stream FileContent) : IRequest<StagedTemplateDto>;
