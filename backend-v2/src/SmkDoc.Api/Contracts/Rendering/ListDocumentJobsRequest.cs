using Microsoft.AspNetCore.Mvc;

namespace SmkDoc.Api.Contracts.Rendering;

public sealed class ListDocumentJobsRequest
{
    [FromQuery(Name = "cursor")]
    public string? Cursor { get; init; }

    [FromQuery(Name = "limit")]
    public int Limit { get; init; } = 50;

    [FromQuery(Name = "status")]
    public string? Status { get; init; }
}
