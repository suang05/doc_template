using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Features.Authoring.Abstractions;

public interface ITemplateReadModel
{
    Task<PagedResult<TemplateSummaryDto>> ListAsync(TemplateListFilter filter, CancellationToken ct);

    Task<TemplateDto?> GetByIdAsync(Guid templateId, CancellationToken ct);

    Task<IReadOnlyList<TemplateVersionDto>> ListVersionsAsync(Guid templateId, CancellationToken ct);
}

public sealed record TemplateListFilter(
    int Page,
    int PageSize,
    string? Search,
    string? Category,
    string? Sort);
