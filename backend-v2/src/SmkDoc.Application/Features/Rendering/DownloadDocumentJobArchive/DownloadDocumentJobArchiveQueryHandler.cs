using System.Security.Cryptography;
using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Common.Models;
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

        var isArchiveDownloadable = string.Equals(detail.Status, nameof(DocumentJobStatus.Succeeded), StringComparison.Ordinal)
            || string.Equals(detail.Status, nameof(DocumentJobStatus.PartiallySucceeded), StringComparison.Ordinal);
        var archiveKey = isArchiveDownloadable
            ? await readModel.FindArchiveStorageKeyAsync(request.JobId, cancellationToken)
            : null;
        if (string.IsNullOrWhiteSpace(archiveKey))
        {
            throw new ConflictException($"Archive is not available for document job '{detail.Id}' (status: '{detail.Status}').");
        }

        var stream = await storagePort.DownloadAsync(archiveKey, cancellationToken);
        var sha256Hex = await ComputeStreamSha256Async(stream, cancellationToken);
        return new BinaryStreamDto
        {
            Content = stream,
            ContentType = "application/zip",
            FileName = $"job-{detail.Id:D}-archive.zip",
            Sha256Hex = sha256Hex,
            FileSizeBytes = stream.CanSeek ? stream.Length : null,
        };
    }

    private static async Task<string> ComputeStreamSha256Async(Stream stream, CancellationToken ct)
    {
        if (!stream.CanSeek)
        {
            return string.Empty;
        }

        stream.Position = 0;
        var hash = await SHA256.HashDataAsync(stream, ct);
        stream.Position = 0;
        return Convert.ToHexStringLower(hash);
    }
}
