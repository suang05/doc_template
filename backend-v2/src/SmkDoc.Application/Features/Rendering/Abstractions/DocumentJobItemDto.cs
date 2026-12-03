namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed record DocumentJobItemDto
{
    public required Guid Id { get; init; }

    public required int ItemIndex { get; init; }

    public required string DocumentRef { get; init; }

    public required string Status { get; init; }

    public Guid? DocumentId { get; init; }

    public string? ErrorCode { get; init; }

    public string? ErrorDetail { get; init; }

    public int? RenderDurationMs { get; init; }
}
