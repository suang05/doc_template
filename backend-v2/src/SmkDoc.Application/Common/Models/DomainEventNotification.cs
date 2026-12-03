using MediatR;
using SmkDoc.Domain.Common;

namespace SmkDoc.Application.Common.Models;

public sealed record DomainEventNotification<TEvent>(TEvent DomainEvent, Guid? TenantId, string? TraceId) : INotification
    where TEvent : IDomainEvent;
