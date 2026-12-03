using MediatR;
using SmkDoc.Application.Features.Rendering.Abstractions;

namespace SmkDoc.Application.Features.Rendering.DownloadDocumentJobArchive;

public sealed record DownloadDocumentJobArchiveQuery(Guid JobId) : IRequest<BinaryStreamDto>;
