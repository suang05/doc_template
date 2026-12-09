using Microsoft.AspNetCore.Mvc;

namespace SmkDoc.Api.Contracts.Authoring;

public sealed record ListTemplatesRequest
{
    [FromQuery(Name = "page")]
    public int Page { get; init; } = 1;

    [FromQuery(Name = "pageSize")]
    public int PageSize { get; init; } = 20;

    [FromQuery(Name = "search")]
    public string? Search { get; init; }

    [FromQuery(Name = "category")]
    public string? Category { get; init; }

    [FromQuery(Name = "sort")]
    public string? Sort { get; init; }
}
