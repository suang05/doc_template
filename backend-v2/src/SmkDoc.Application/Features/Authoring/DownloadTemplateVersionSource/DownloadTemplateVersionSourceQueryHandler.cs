using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Authoring.Abstractions;
using SmkDoc.Domain.Authoring;
using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Application.Features.Authoring.DownloadTemplateVersionSource;

public sealed class DownloadTemplateVersionSourceQueryHandler(
    ITemplateReadModel readModel,
    IStoragePort storagePort) : IRequestHandler<DownloadTemplateVersionSourceQuery, BinaryStreamDto>
{
    public async Task<BinaryStreamDto> Handle(
        DownloadTemplateVersionSourceQuery request,
        CancellationToken cancellationToken)
    {
        var target = await readModel.FindVersionSourceTargetAsync(
            request.TemplateId,
            request.VersionNumber,
            cancellationToken)
            ?? throw NotFoundException.For<Template>(request.TemplateId);

        var (contentType, ext) = ResolveFormatMetadata(target.Format);
        var stream = await storagePort.DownloadAsync(target.StorageKey, cancellationToken);

        return new BinaryStreamDto
        {
            Content = stream,
            ContentType = contentType,
            FileName = $"{target.TemplateSlug}-v{target.VersionNumber}.{ext}",
            Sha256Hex = target.Sha256Hex,
        };
    }

    private static (string ContentType, string Extension) ResolveFormatMetadata(string format) =>
        format.ToUpperInvariant() switch
        {
            "HTML" => ("text/html; charset=utf-8", "html"),
            "DOCX" => ("application/vnd.openxmlformats-officedocument.wordprocessingml.document", "docx"),
            "XLSX" => ("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "xlsx"),
            _ => ("application/octet-stream", "bin"),
        };
}
