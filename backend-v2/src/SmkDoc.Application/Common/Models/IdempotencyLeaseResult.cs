namespace SmkDoc.Application.Common.Models;

public sealed record IdempotencyLeaseResult
{
    public required bool Acquired { get; init; }

    public required Guid RecordId { get; init; }

    public required IdempotencyStatus Status { get; init; }

    public required string PayloadFingerprint { get; init; }

    public string? ResponseJson { get; init; }
}
