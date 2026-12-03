using MediatR;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Application.Features.Rendering.GetDocumentById;

public sealed class GetDocumentByIdQueryHandler(IDocumentReadModel readModel)
    : IRequestHandler<GetDocumentByIdQuery, DocumentDto>
{
    public async Task<DocumentDto> Handle(GetDocumentByIdQuery request, CancellationToken cancellationToken) =>
        await readModel.FindByIdAsync(request.DocumentId, cancellationToken)
            ?? throw NotFoundException.For<Document>(request.DocumentId);
}
