using MediatR;
using SmkDoc.Application.Features.Rendering.Abstractions;

namespace SmkDoc.Application.Features.Rendering.GetDocumentJobById;

public sealed record GetDocumentJobByIdQuery(Guid JobId) : IRequest<DocumentJobDetailDto>;
