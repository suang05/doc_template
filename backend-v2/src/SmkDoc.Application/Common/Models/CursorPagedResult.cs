namespace SmkDoc.Application.Common.Models;

public sealed record CursorPagedResult<T>(
    IReadOnlyList<T> Items,
    string? NextCursor,
    int Limit,
    bool HasMore);
