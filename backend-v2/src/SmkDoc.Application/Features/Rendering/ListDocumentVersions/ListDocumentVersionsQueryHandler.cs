using MediatR;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Application.Features.Rendering.ListDocumentVersions;

public sealed class ListDocumentVersionsQueryHandler(IDocumentReadModel readModel)
    : IRequestHandler<ListDocumentVersionsQuery, IReadOnlyList<DocumentVersionDto>>
{
    public async Task<IReadOnlyList<DocumentVersionDto>> Handle(
        ListDocumentVersionsQuery request,
        CancellationToken cancellationToken) =>
        await readModel.ListVersionsAsync(request.DocumentId, cancellationToken)
            ?? throw NotFoundException.For<Document>(request.DocumentId);
}
