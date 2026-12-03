namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed record GenerationLogSummaryDto
{
    public required Guid Id { get; init; }

    public Guid? DocumentId { get; init; }

    public Guid? DocumentJobId { get; init; }

    public required string TemplateSlug { get; init; }

    public required int TemplateVersionNumber { get; init; }

    public required string Pipeline { get; init; }

    public required string OutputFormat { get; init; }

    public required string Status { get; init; }

    public required string CallerIdentity { get; init; }

    public required string PayloadSha256Hex { get; init; }

    public required long PayloadSizeBytes { get; init; }

    public required bool IsPayloadExternalized { get; init; }

    public required int RenderDurationMs { get; init; }

    public string? ErrorCode { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
