namespace SmkDoc.Application.Features.Rendering.Abstractions;

public interface IDocumentReadModel
{
    Task<DocumentDto?> FindByIdAsync(Guid documentId, CancellationToken ct);

    Task<IReadOnlyList<DocumentVersionDto>?> ListVersionsAsync(Guid documentId, CancellationToken ct);

    Task<DocumentDownloadTarget?> FindDownloadTargetAsync(Guid documentId, int? versionNumber, CancellationToken ct);
}
