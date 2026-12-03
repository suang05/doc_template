namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed record GenerationLogPayloadRecord
{
    public required Guid LogId { get; init; }

    public required string PayloadSha256Hex { get; init; }

    public required long PayloadSizeBytes { get; init; }

    public string? PayloadInlineJson { get; init; }

    public string? PayloadStorageKey { get; init; }
}
