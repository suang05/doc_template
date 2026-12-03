namespace SmkDoc.Api.Contracts.Rendering;

public sealed class ListDocumentJobsRequest
{
    public string? Cursor { get; init; }

    public int Limit { get; init; } = 50;

    public string? Status { get; init; }
}
