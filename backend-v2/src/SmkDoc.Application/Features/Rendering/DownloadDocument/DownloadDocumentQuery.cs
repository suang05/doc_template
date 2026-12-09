using MediatR;
using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Features.Rendering.DownloadDocument;

public sealed record DownloadDocumentQuery(Guid DocumentId, int? VersionNumber) : IRequest<BinaryStreamDto>;
