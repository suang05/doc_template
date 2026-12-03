namespace SmkDoc.Api.Contracts.Authoring;

public sealed record TemplateListQueryParameters
{
    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 20;

    public string? Search { get; init; }

    public string? Category { get; init; }

    public string? Sort { get; init; }
}
