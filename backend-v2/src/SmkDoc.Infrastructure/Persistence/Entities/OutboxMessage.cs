namespace SmkDoc.Infrastructure.Persistence.Entities;

public sealed class OutboxMessage
{
    private OutboxMessage()
    {
    }

    public Guid Id { get; private init; }

    public Guid? TenantId { get; private set; }

    public string EventType { get; private set; } = string.Empty;

    public string PayloadJson { get; private set; } = string.Empty;

    public string? TraceId { get; private set; }

    public int AttemptCount { get; private set; }

    public DateTimeOffset NextAvailableAt { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public DateTimeOffset? ProcessedAt { get; private set; }

    public string? Error { get; private set; }

    public static OutboxMessage Create(
        Guid? tenantId,
        string eventType,
        string payloadJson,
        string? traceId,
        DateTimeOffset occurredAt) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            EventType = eventType,
            PayloadJson = payloadJson,
            TraceId = traceId,
            AttemptCount = 0,
            NextAvailableAt = occurredAt,
            OccurredAt = occurredAt,
        };

    public void MarkProcessed(DateTimeOffset processedAt)
    {
        ProcessedAt = processedAt;
        Error = null;
    }

    public void RecordFailure(string error, DateTimeOffset nextAvailableAt)
    {
        AttemptCount++;
        Error = error;
        NextAvailableAt = nextAvailableAt;
    }
}
