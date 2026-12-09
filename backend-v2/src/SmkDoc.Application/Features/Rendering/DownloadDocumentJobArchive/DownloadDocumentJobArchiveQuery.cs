using MediatR;
using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Features.Rendering.DownloadDocumentJobArchive;

public sealed record DownloadDocumentJobArchiveQuery(Guid JobId) : IRequest<BinaryStreamDto>;
