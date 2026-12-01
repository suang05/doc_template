namespace SmkDoc.Application.Common.Interfaces;

public interface IEventBus
{
    Task PublishAsync(Guid eventId, string eventType, string payloadJson, string? traceId, CancellationToken ct);
}
