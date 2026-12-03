using SmkDoc.Domain.Common;

namespace SmkDoc.Domain.Rendering;

public sealed record DocumentGeneratedDomainEvent : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.CreateVersion7();

    public required Guid DocumentId { get; init; }

    public required Guid TenantId { get; init; }

    public required string DocumentRef { get; init; }

    public required int VersionNumber { get; init; }

    public required string OutputFormat { get; init; }

    public required long FileSizeBytes { get; init; }

    public required string Sha256Hex { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }
}
