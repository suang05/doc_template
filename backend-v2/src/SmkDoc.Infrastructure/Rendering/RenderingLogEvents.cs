using Microsoft.Extensions.Logging;

namespace SmkDoc.Infrastructure.Rendering;

internal static partial class RenderingLogEvents
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Gotenberg conversion failed with HTTP {StatusCode} at endpoint {Endpoint}")]
    public static partial void GotenbergFailed(ILogger logger, int statusCode, string endpoint);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Best-effort orphan artifact delete failed for {StorageKey}")]
    public static partial void OrphanCleanupFailed(ILogger logger, string storageKey, Exception exception);
}
