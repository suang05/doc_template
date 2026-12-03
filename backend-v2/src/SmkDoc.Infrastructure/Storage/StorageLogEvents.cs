using Microsoft.Extensions.Logging;

namespace SmkDoc.Infrastructure.Storage;

internal static partial class StorageLogEvents
{
    [LoggerMessage(
        EventId = 4201,
        Level = LogLevel.Error,
        Message = "Object storage operation '{Operation}' failed for key '{ObjectKey}'.")]
    public static partial void StorageOperationFailed(
        ILogger logger,
        string operation,
        string objectKey,
        Exception ex);

    [LoggerMessage(
        EventId = 4202,
        Level = LogLevel.Warning,
        Message = "Best-effort orphan object cleanup failed for key '{ObjectKey}'.")]
    public static partial void OrphanCleanupFailed(
        ILogger logger,
        string objectKey,
        Exception ex);
}
