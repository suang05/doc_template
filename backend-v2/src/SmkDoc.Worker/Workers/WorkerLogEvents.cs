using Microsoft.Extensions.Logging;

namespace SmkDoc.Worker.Workers;

internal static partial class WorkerLogEvents
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Worker role '{Role}' started (WorkerId: {WorkerId})")]
    public static partial void RoleStarted(ILogger logger, string role, string workerId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception in worker role '{Role}' polling loop; backing off before retry")]
    public static partial void LoopFailed(ILogger logger, string role, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox event '{EventType}' ({EventId}) delivery failed on attempt {AttemptCount}; scheduled for retry")]
    public static partial void OutboxDeliveryFailed(ILogger logger, Guid eventId, string eventType, int attemptCount, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Retention cleanup cycle removed {PurgedCount} expired records")]
    public static partial void RetentionCycleCompleted(ILogger logger, int purgedCount);
}
