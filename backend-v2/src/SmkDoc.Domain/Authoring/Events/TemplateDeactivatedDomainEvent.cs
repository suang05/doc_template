using SmkDoc.Domain.Common;

namespace SmkDoc.Domain.Authoring.Events;

public sealed record TemplateDeactivatedDomainEvent : IDomainEvent
{
    public required Guid EventId { get; init; }

    public required TemplateId TemplateId { get; init; }

    public required TenantId TenantId { get; init; }

    public required string Slug { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }
}
