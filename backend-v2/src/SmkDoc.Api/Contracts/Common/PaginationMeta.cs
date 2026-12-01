using System.Diagnostics.CodeAnalysis;

namespace SmkDoc.Api.Contracts.Common;

[ExcludeFromCodeCoverage]
public sealed record PaginationMeta(
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages,
    bool HasNextPage,
    bool HasPreviousPage);
