using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Features.Rendering.Abstractions;

public interface IGenerationLogReadModel
{
    Task<CursorPagedResult<GenerationLogSummaryDto>> ListAsync(
        string? cursor,
        int limit,
        string? templateSlug,
        string? status,
        CancellationToken ct);

    Task<GenerationLogPayloadRecord?> FindPayloadRecordAsync(Guid logId, CancellationToken ct);
}
