using MediatR;
using SmkDoc.Application.Features.Rendering.Abstractions;

namespace SmkDoc.Application.Features.Rendering.GetDocumentById;

public sealed record GetDocumentByIdQuery(Guid DocumentId) : IRequest<DocumentDto>;
