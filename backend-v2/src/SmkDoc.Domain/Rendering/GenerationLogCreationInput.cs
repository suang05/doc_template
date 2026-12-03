using SmkDoc.Domain.Common;

namespace SmkDoc.Domain.Rendering;

public sealed record GenerationLogCreationInput
{
    public required GenerationLogId Id { get; init; }

    public required TenantId TenantId { get; init; }

    public Guid? DocumentId { get; init; }

    public Guid? DocumentJobId { get; init; }

    public required string TemplateSlug { get; init; }

    public required int TemplateVersionNumber { get; init; }

    public required ExecutionPipeline Pipeline { get; init; }

    public required OutputFormat OutputFormat { get; init; }

    public required GenerationLogStatus Status { get; init; }

    public required string CallerIdentity { get; init; }

    public required Sha256Hash PayloadSha256 { get; init; }

    public required long PayloadSizeBytes { get; init; }

    public string? PayloadInlineJson { get; init; }

    public string? PayloadStorageKey { get; init; }

    public required int RenderDurationMs { get; init; }

    public string? ErrorCode { get; init; }
}
