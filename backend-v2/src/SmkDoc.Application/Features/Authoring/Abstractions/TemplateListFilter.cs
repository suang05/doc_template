namespace SmkDoc.Application.Features.Authoring.Abstractions;

public sealed record TemplateListFilter(
    int Page,
    int PageSize,
    string? Search,
    string? Category,
    string? Sort);
