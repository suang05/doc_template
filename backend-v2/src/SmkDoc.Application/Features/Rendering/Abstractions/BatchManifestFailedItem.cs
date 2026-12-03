namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed record BatchManifestFailedItem
{
    public required int ItemIndex { get; init; }

    public required string DocumentRef { get; init; }

    public required string ErrorCode { get; init; }

    public required string ErrorDetail { get; init; }
}
