using System.Diagnostics.CodeAnalysis;

namespace SmkDoc.Api.Contracts.Common;

[ExcludeFromCodeCoverage]
public sealed record CursorPaginationMeta(
    string? NextCursor,
    int Limit,
    bool HasMore);
