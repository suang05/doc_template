using MediatR;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Application.Features.Rendering.GetDocumentJobById;

public sealed class GetDocumentJobByIdQueryHandler(IDocumentJobReadModel readModel)
    : IRequestHandler<GetDocumentJobByIdQuery, DocumentJobDetailDto>
{
    public async Task<DocumentJobDetailDto> Handle(GetDocumentJobByIdQuery request, CancellationToken cancellationToken) =>
        await readModel.FindByIdAsync(request.JobId, cancellationToken)
            ?? throw NotFoundException.For<DocumentJob>(request.JobId);
}
