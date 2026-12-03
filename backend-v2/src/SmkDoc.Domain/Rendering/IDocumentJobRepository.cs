namespace SmkDoc.Domain.Rendering;

public interface IDocumentJobRepository
{
    Task<DocumentJob?> FindByIdWithItemsAsync(DocumentJobId id, CancellationToken ct);

    void Add(DocumentJob job);
}
