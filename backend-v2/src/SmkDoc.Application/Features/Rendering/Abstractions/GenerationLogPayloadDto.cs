namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed record GenerationLogPayloadDto
{
    public required Guid LogId { get; init; }

    public required string PayloadSha256Hex { get; init; }

    public required long PayloadSizeBytes { get; init; }

    public required string PayloadJson { get; init; }
}
