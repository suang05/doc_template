using System.Collections.Frozen;
using System.Text.Json;
using MediatR;
using Microsoft.Extensions.Logging;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Common.Models;
using SmkDoc.Domain.Common;
using SmkDoc.Infrastructure.Persistence;

namespace SmkDoc.Infrastructure.Messaging;

public sealed class MediatROutboxEventBus(
    IPublisher publisher,
    ILogger<MediatROutboxEventBus> logger) : IEventBus
{
    private static readonly FrozenDictionary<string, Type> DomainEventTypes =
        typeof(IDomainEvent).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && typeof(IDomainEvent).IsAssignableFrom(t))
            .ToFrozenDictionary(t => t.Name, StringComparer.Ordinal);

    public async Task PublishAsync(Guid eventId, string eventType, string payloadJson, string? traceId, CancellationToken ct)
    {
        if (!DomainEventTypes.TryGetValue(eventType, out var eventClrType))
        {
            MessagingLogEvents.UnknownOutboxEventType(logger, eventId, eventType);
            return;
        }

        var deserialized = JsonSerializer.Deserialize(payloadJson, eventClrType, PlatformJsonOptions.Default);
        if (deserialized is not IDomainEvent domainEvent)
        {
            MessagingLogEvents.UnknownOutboxEventType(logger, eventId, eventType);
            return;
        }

        Guid? tenantId = null;
        var tenantProp = eventClrType.GetProperty("TenantId");
        if (tenantProp?.GetValue(domainEvent) is Guid g)
        {
            tenantId = g;
        }
        else if (tenantProp?.GetValue(domainEvent) is TenantId tid)
        {
            tenantId = tid.Value;
        }

        var notificationType = typeof(DomainEventNotification<>).MakeGenericType(eventClrType);
        var notification = (INotification)Activator.CreateInstance(notificationType, domainEvent, tenantId, traceId)!;
        await publisher.Publish(notification, ct);
    }
}
