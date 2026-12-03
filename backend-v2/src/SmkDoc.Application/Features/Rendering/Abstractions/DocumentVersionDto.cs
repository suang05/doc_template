namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed record DocumentVersionDto
{
    public required Guid Id { get; init; }

    public required int VersionNumber { get; init; }

    public required int TemplateVersionNumber { get; init; }

    public required string OutputFormat { get; init; }

    public required long FileSizeBytes { get; init; }

    public required string Sha256Hex { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
