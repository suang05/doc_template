namespace SmkDoc.Application.Common.Models;

public sealed record OutboxClaimRecord
{
    public required Guid Id { get; init; }

    public Guid? TenantId { get; init; }

    public required string EventType { get; init; }

    public required string PayloadJson { get; init; }

    public string? TraceId { get; init; }

    public required int AttemptCount { get; init; }
}
