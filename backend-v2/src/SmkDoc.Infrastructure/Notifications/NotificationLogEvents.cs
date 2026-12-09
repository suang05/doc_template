using Microsoft.Extensions.Logging;

namespace SmkDoc.Infrastructure.Notifications;

internal static partial class NotificationLogEvents
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Webhook delivered (DeliveryId: {DeliveryId}, Event: {EventType}, Status: {StatusCode})")]
    public static partial void WebhookDelivered(ILogger logger, string deliveryId, string eventType, int statusCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Webhook delivery failed (DeliveryId: {DeliveryId}, Event: {EventType}, Status: {StatusCode})")]
    public static partial void WebhookDeliveryFailed(ILogger logger, string deliveryId, string eventType, int statusCode);
}
