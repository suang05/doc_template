using System.IO.Compression;
using System.Text;
using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Features.Rendering.Abstractions;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Application.Features.Rendering.GetGenerationLogPayload;

public sealed class GetGenerationLogPayloadQueryHandler(
    IGenerationLogReadModel readModel,
    IStoragePort storagePort) : IRequestHandler<GetGenerationLogPayloadQuery, GenerationLogPayloadDto>
{
    public async Task<GenerationLogPayloadDto> Handle(GetGenerationLogPayloadQuery request, CancellationToken cancellationToken)
    {
        var record = await readModel.FindPayloadRecordAsync(request.LogId, cancellationToken)
            ?? throw NotFoundException.For<GenerationLog>(request.LogId);

        string payloadJson;
        if (!string.IsNullOrEmpty(record.PayloadInlineJson))
        {
            payloadJson = record.PayloadInlineJson;
        }
        else if (!string.IsNullOrWhiteSpace(record.PayloadStorageKey))
        {
            await using var compressed = await storagePort.DownloadAsync(record.PayloadStorageKey, cancellationToken);
            await using var gzip = new GZipStream(compressed, CompressionMode.Decompress);
            using var reader = new StreamReader(gzip, Encoding.UTF8);
            payloadJson = await reader.ReadToEndAsync(cancellationToken);
        }
        else
        {
            payloadJson = "{}";
        }

        return new GenerationLogPayloadDto
        {
            LogId = record.LogId,
            PayloadSha256Hex = record.PayloadSha256Hex,
            PayloadSizeBytes = record.PayloadSizeBytes,
            PayloadJson = payloadJson,
        };
    }
}
