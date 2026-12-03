using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Features.Authoring.Abstractions;

public interface IFontReadModel
{
    Task<PagedResult<FontDto>> ListAsync(int page, int pageSize, string? search, CancellationToken ct);

    Task<FontDto?> GetByIdAsync(Guid fontId, CancellationToken ct);
}
