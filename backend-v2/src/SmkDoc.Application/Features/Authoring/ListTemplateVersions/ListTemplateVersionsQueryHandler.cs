using MediatR;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Application.Features.Authoring.ListTemplateVersions;

public sealed class ListTemplateVersionsQueryHandler(ITemplateReadModel readModel)
    : IRequestHandler<ListTemplateVersionsQuery, IReadOnlyList<TemplateVersionDto>>
{
    public async Task<IReadOnlyList<TemplateVersionDto>> Handle(
        ListTemplateVersionsQuery request,
        CancellationToken cancellationToken) =>
        await readModel.ListVersionsAsync(request.TemplateId, cancellationToken)
            ?? throw NotFoundException.For<Template>(request.TemplateId);
}
