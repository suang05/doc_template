using SmkDoc.Domain.Rendering;

namespace SmkDoc.Infrastructure.Persistence.Repositories;

public sealed class GenerationLogRepository(AppDbContext dbContext) : IGenerationLogRepository
{
    public void Add(GenerationLog log) => dbContext.GenerationLogs.Add(log);
}
