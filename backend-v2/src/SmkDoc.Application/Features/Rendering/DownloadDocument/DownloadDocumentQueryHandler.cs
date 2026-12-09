using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Application.Features.Rendering.DownloadDocument;

public sealed class DownloadDocumentQueryHandler(
    IDocumentReadModel readModel,
    IStoragePort storagePort) : IRequestHandler<DownloadDocumentQuery, BinaryStreamDto>
{
    public async Task<BinaryStreamDto> Handle(DownloadDocumentQuery request, CancellationToken cancellationToken)
    {
        var target = await readModel.FindDownloadTargetAsync(request.DocumentId, request.VersionNumber, cancellationToken)
            ?? throw NotFoundException.For<Document>(request.DocumentId);

        var format = RenderingMappings.ParseOutputFormat(target.OutputFormat);
        var (contentType, ext) = RenderingMappings.GetFormatMetadata(format);
        var stream = await storagePort.DownloadAsync(target.StorageKey, cancellationToken);

        return new BinaryStreamDto
        {
            Content = stream,
            ContentType = contentType,
            FileName = $"{target.DocumentRef}-v{target.VersionNumber}.{ext}",
            Sha256Hex = target.Sha256Hex,
            FileSizeBytes = target.FileSizeBytes,
        };
    }
}
