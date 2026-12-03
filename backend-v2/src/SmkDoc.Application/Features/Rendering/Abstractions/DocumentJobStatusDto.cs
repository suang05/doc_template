using SmkDoc.Application.Common.Models;

namespace SmkDoc.Application.Features.Rendering.Abstractions;

public sealed record DocumentJobStatusDto : IVersionedDto
{
    public required Guid Id { get; init; }

    public required string Status { get; init; }

    public required int TotalCount { get; init; }

    public required int SucceededCount { get; init; }

    public required int FailedCount { get; init; }

    public required bool CancelRequested { get; init; }

    public required long Version { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? CompletedAt { get; init; }
}
