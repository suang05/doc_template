using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Features.Rendering.Abstractions;

public interface IDocumentJobReadModel
{
    Task<CursorPagedResult<DocumentJobSummaryDto>> ListAsync(
        string? cursor,
        int limit,
        string? status,
        CancellationToken ct);

    Task<DocumentJobDetailDto?> FindByIdAsync(Guid jobId, CancellationToken ct);

    Task<string?> FindArchiveStorageKeyAsync(Guid jobId, CancellationToken ct);
}
