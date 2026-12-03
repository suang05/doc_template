using System.Text.Json;
using MediatR;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Tenancy.Abstractions;
using SmkDoc.Domain.Rendering;

namespace SmkDoc.Application.Features.Rendering.Notifications;

public sealed class DocumentJobCompletedWebhookHandler(
    ITenantWebhookReader webhookReader,
    ISecretEncryptor secretEncryptor,
    IWebhookDispatcher webhookDispatcher,
    JsonSerializerOptions jsonOptions) : INotificationHandler<DomainEventNotification<DocumentJobCompletedDomainEvent>>
{
    public async Task Handle(
        DomainEventNotification<DocumentJobCompletedDomainEvent> notification,
        CancellationToken cancellationToken)
    {
        var target = await webhookReader.GetWebhookTargetAsync(notification.DomainEvent.TenantId, cancellationToken);
        if (target is null)
        {
            return;
        }

        var secret = secretEncryptor.Decrypt(target.EncryptedHmacSecret);
        var payloadJson = JsonSerializer.Serialize(notification.DomainEvent, jsonOptions);
        await webhookDispatcher.DispatchAsync(
            new WebhookDispatchRequest
            {
                CallbackUrl = target.CallbackUrl,
                EventType = "document_job.completed",
                PayloadJson = payloadJson,
                HmacSecret = secret,
                AllowedEgressCidrs = target.AllowedEgressCidrs,
            },
            cancellationToken);
    }
}
