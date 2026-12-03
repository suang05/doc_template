namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed record AuditPayloadPreparation
{
    public required string PayloadSha256Hex { get; init; }

    public required long PayloadSizeBytes { get; init; }

    public string? PayloadInlineJson { get; init; }

    public string? PayloadStorageKey { get; init; }
}
