namespace SmkDoc.Domain.Rendering;

public interface IDocumentRepository
{
    Task<Document?> FindByIdWithVersionsAsync(DocumentId id, CancellationToken ct);

    Task<Document?> FindByRefWithVersionsAsync(string documentRef, CancellationToken ct);

    Task<int> CountCreatedInMonthAsync(DateTimeOffset monthStartUtc, DateTimeOffset nextMonthStartUtc, CancellationToken ct);

    void Add(Document document);
}
