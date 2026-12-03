using Microsoft.EntityFrameworkCore;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Infrastructure.Persistence.Repositories;

public sealed class DocumentJobRepository(AppDbContext dbContext) : IDocumentJobRepository
{
    public Task<DocumentJob?> FindByIdWithItemsAsync(DocumentJobId id, CancellationToken ct) =>
        RlsQueryRunner.RunAsync(
            dbContext,
            () => dbContext.DocumentJobs.Include(j => j.Items).SingleOrDefaultAsync(j => j.Id == id, ct),
            ct);

    public void Add(DocumentJob job) => dbContext.DocumentJobs.Add(job);
}
