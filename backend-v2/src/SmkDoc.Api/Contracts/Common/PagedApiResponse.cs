using System.Diagnostics.CodeAnalysis;
using SmkDoc.Application.Common.Models;

namespace SmkDoc.Api.Contracts.Common;

[ExcludeFromCodeCoverage]
public sealed record PagedApiResponse<T>(IReadOnlyList<T> Data, PaginationMeta Meta)
{
    public static PagedApiResponse<T> From(PagedResult<T> result) =>
        new(
            result.Items,
            new PaginationMeta(
                result.Page,
                result.PageSize,
                result.TotalCount,
                result.TotalPages,
                result.HasNextPage,
                result.HasPreviousPage));
}
