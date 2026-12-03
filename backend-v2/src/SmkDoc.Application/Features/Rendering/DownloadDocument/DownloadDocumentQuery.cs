using MediatR;
using SmkDoc.Application.Features.Rendering.Abstractions;

namespace SmkDoc.Application.Features.Rendering.DownloadDocument;

public sealed record DownloadDocumentQuery(Guid DocumentId, int? VersionNumber) : IRequest<BinaryStreamDto>;
