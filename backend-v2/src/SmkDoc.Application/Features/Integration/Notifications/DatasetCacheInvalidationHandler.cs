using MediatR;
using SmkDoc.Application.Common.Models;
using SmkDoc.Application.Features.Integration.Abstractions;
using SmkDoc.Domain.Integration.Events;

namespace SmkDoc.Application.Features.Integration.Notifications;

public sealed class DatasetCacheInvalidationHandler(
    IDatasetCacheInvalidator cacheInvalidator) : INotificationHandler<DomainEventNotification<DatasetUpdatedDomainEvent>>
{
    public Task Handle(
        DomainEventNotification<DatasetUpdatedDomainEvent> notification,
        CancellationToken cancellationToken) =>
        cacheInvalidator.InvalidateDatasetAsync(
            notification.DomainEvent.TenantId.Value,
            notification.DomainEvent.DatasetId.Value,
            cancellationToken);
}
