using MediatR;
using SmkDoc.Application.Features.Authoring.Abstractions;

namespace SmkDoc.Application.Features.Authoring.ListTemplateVersions;

public sealed record ListTemplateVersionsQuery(Guid TemplateId) : IRequest<IReadOnlyList<TemplateVersionDto>>;

public sealed class ListTemplateVersionsQueryHandler(ITemplateReadModel readModel)
    : IRequestHandler<ListTemplateVersionsQuery, IReadOnlyList<TemplateVersionDto>>
{
    public Task<IReadOnlyList<TemplateVersionDto>> Handle(ListTemplateVersionsQuery request, CancellationToken cancellationToken) =>
        readModel.ListVersionsAsync(request.TemplateId, cancellationToken);
}
