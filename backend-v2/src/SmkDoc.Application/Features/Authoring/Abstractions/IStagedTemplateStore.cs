namespace SmkDoc.Application.Features.Authoring.Abstractions;

public interface IStagedTemplateStore
{
    DateTimeOffset UtcNow { get; }

    Task SaveAsync(StagedTemplateRecord record, CancellationToken ct);

    Task<StagedTemplateRecord?> GetAsync(Guid tenantId, Guid stagedId, CancellationToken ct);

    Task DeleteAsync(Guid tenantId, Guid stagedId, CancellationToken ct);
}
