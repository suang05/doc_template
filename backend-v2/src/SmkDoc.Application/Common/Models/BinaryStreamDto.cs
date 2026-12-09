namespace SmkDoc.Application.Common.Models;

public sealed record BinaryStreamDto
{
    public required Stream Content { get; init; }

    public required string ContentType { get; init; }

    public required string FileName { get; init; }

    public required string Sha256Hex { get; init; }

    public long? FileSizeBytes { get; init; }
}
