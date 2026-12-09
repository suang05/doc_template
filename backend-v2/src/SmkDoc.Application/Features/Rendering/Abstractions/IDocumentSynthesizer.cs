using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Features.Rendering.Abstractions;

public interface IDocumentSynthesizer
{
    Task<SynthesizedArtifact> SynthesizeAndUploadAsync(SynthesisUploadInput input, CancellationToken ct);

    Task<BinaryStreamDto> RenderPreviewStreamAsync(PreviewRenderInput input, CancellationToken ct);

    Task<AuditPayloadPreparation> PrepareAuditPayloadAsync(
        Guid tenantId,
        Guid logId,
        ReadOnlyMemory<byte> payloadUtf8,
        DateTimeOffset timestamp,
        CancellationToken ct);

    Task<BatchArchiveResult> PackageBatchArchiveAsync(BatchArchiveInput input, CancellationToken ct);

    Task TryDeleteOrphanAsync(string storageKey, CancellationToken ct);
}
