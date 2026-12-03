namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed record SynthesizedArtifact
{
    public required string StorageKey { get; init; }

    public required long FileSizeBytes { get; init; }

    public required string Sha256Hex { get; init; }

    public required int RenderDurationMs { get; init; }
}
