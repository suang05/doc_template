using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Application.Features.Rendering.DownloadDocumentJobArchive;

public sealed class DownloadDocumentJobArchiveQueryHandler(
    IDocumentJobReadModel readModel,
    IStoragePort storagePort) : IRequestHandler<DownloadDocumentJobArchiveQuery, BinaryStreamDto>
{
    public async Task<BinaryStreamDto> Handle(DownloadDocumentJobArchiveQuery request, CancellationToken cancellationToken)
    {
        var detail = await readModel.FindByIdAsync(request.JobId, cancellationToken)
            ?? throw NotFoundException.For<DocumentJob>(request.JobId);

        var archiveKey = await readModel.FindArchiveStorageKeyAsync(request.JobId, cancellationToken);
        if (string.IsNullOrWhiteSpace(archiveKey))
        {
            throw new ConflictException($"Archive is not available for document job '{detail.Id}' (status: '{detail.Status}').");
        }

        var stream = await storagePort.DownloadAsync(archiveKey, cancellationToken);
        return new BinaryStreamDto
        {
            Content = stream,
            ContentType = "application/zip",
            FileName = $"job-{detail.Id:D}-archive.zip",
            Sha256Hex = string.Empty,
        };
    }
}
