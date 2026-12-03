using Microsoft.Extensions.Logging;

namespace SmkDoc.Infrastructure.Notifications;

internal static partial class NotificationLogEvents
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Webhook delivered (DeliveryId: {DeliveryId}, Event: {EventType}, Status: {StatusCode})")]
    public static partial void WebhookDelivered(ILogger logger, string deliveryId, string eventType, int statusCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Webhook delivery failed (DeliveryId: {DeliveryId}, Event: {EventType}, Status: {StatusCode})")]
    public static partial void WebhookDeliveryFailed(ILogger logger, string deliveryId, string eventType, int statusCode);

    [LoggerMessage(Level = LogLevel.Information, Message = "SMTP disabled; skipped sending email '{Subject}'")]
    public static partial void SmtpDisabledSkipped(ILogger logger, string subject);

    [LoggerMessage(Level = LogLevel.Information, Message = "Transactional email sent '{Subject}'")]
    public static partial void EmailSent(ILogger logger, string subject);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Transactional email delivery failed for '{Subject}'")]
    public static partial void EmailDeliveryFailed(ILogger logger, string subject, Exception exception);
}
