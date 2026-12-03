using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed record DocumentJobDetailDto : IVersionedDto
{
    public required Guid Id { get; init; }

    public required Guid TemplateId { get; init; }

    public required int TemplateVersionNumber { get; init; }

    public required string OutputFormat { get; init; }

    public required string Status { get; init; }

    public required int TotalCount { get; init; }

    public required int SucceededCount { get; init; }

    public required int FailedCount { get; init; }

    public required bool BundleAsZip { get; init; }

    public required bool HasArchive { get; init; }

    public required bool CancelRequested { get; init; }

    public required int AttemptCount { get; init; }

    public required IReadOnlyList<DocumentJobItemDto> Items { get; init; }

    public required long Version { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset UpdatedAt { get; init; }

    public DateTimeOffset? CompletedAt { get; init; }
}
