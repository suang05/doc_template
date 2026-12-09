using Microsoft.AspNetCore.Mvc;

namespace SmkDoc.Api.Contracts.Rendering;

public sealed class ListGenerationLogsRequest
{
    [FromQuery(Name = "cursor")]
    public string? Cursor { get; init; }

    [FromQuery(Name = "limit")]
    public int Limit { get; init; } = 50;

    [FromQuery(Name = "templateSlug")]
    public string? TemplateSlug { get; init; }

    [FromQuery(Name = "status")]
    public string? Status { get; init; }
}
