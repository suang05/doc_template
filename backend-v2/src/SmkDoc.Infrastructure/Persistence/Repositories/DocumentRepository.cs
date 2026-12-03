using Microsoft.EntityFrameworkCore;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Infrastructure.Persistence.Repositories;

public sealed class DocumentRepository(AppDbContext dbContext) : IDocumentRepository
{
    public Task<Document?> FindByIdWithVersionsAsync(DocumentId id, CancellationToken ct) =>
        RlsQueryRunner.RunAsync(
            dbContext,
            () => dbContext.Documents.Include(d => d.Versions).SingleOrDefaultAsync(d => d.Id == id, ct),
            ct);

    public Task<Document?> FindByRefWithVersionsAsync(string documentRef, CancellationToken ct) =>
        RlsQueryRunner.RunAsync(
            dbContext,
            () => dbContext.Documents.Include(d => d.Versions).SingleOrDefaultAsync(d => d.DocumentRef == documentRef, ct),
            ct);

    public Task<int> CountCreatedInMonthAsync(DateTimeOffset monthStartUtc, DateTimeOffset nextMonthStartUtc, CancellationToken ct) =>
        RlsQueryRunner.RunAsync(
            dbContext,
            () => dbContext.Documents.CountAsync(d => d.CreatedAt >= monthStartUtc && d.CreatedAt < nextMonthStartUtc, ct),
            ct);

    public void Add(Document document) => dbContext.Documents.Add(document);
}
