using MediatR;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.ListTemplateVersions;

public sealed record ListTemplateVersionsQuery(Guid TemplateId) : IRequest<IReadOnlyList<TemplateVersionDto>>;
