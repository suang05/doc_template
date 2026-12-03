namespace SmkDoc.Api.Contracts.Rendering;

public sealed class ListGenerationLogsRequest
{
    public string? Cursor { get; init; }

    public int Limit { get; init; } = 50;

    public string? TemplateSlug { get; init; }

    public string? Status { get; init; }
}
