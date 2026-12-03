using Microsoft.Extensions.Logging;

namespace SmkDoc.Infrastructure.Messaging;

internal static partial class MessagingLogEvents
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipping unknown outbox event type '{EventType}' (EventId: {EventId})")]
    public static partial void UnknownOutboxEventType(ILogger logger, Guid eventId, string eventType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Best-effort retention storage cleanup failed for '{StorageKey}'")]
    public static partial void RetentionStorageCleanupFailed(ILogger logger, string storageKey, Exception exception);
}
