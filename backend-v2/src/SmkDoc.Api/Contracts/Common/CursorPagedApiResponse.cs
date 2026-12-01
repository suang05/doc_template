using System.Diagnostics.CodeAnalysis;
using SmkDoc.Application.Common.Models;

namespace SmkDoc.Api.Contracts.Common;

[ExcludeFromCodeCoverage]
public sealed record CursorPagedApiResponse<T>(IReadOnlyList<T> Data, CursorPaginationMeta Meta)
{
    public static CursorPagedApiResponse<T> From(CursorPagedResult<T> result) =>
        new(
            result.Items,
            new CursorPaginationMeta(result.NextCursor, result.Limit, result.HasMore));
}
