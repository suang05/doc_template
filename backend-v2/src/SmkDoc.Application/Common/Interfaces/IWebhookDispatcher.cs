namespace SmkDoc.Application.Common.Interfaces;

public interface IWebhookDispatcher
{
    Task DispatchAsync(WebhookDispatchRequest request, CancellationToken ct);
}
