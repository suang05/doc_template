using MediatR;
using SmkDoc.Application.Features.Rendering.Abstractions;

namespace SmkDoc.Application.Features.Rendering.ListDocumentVersions;

public sealed record ListDocumentVersionsQuery(Guid DocumentId) : IRequest<IReadOnlyList<DocumentVersionDto>>;
