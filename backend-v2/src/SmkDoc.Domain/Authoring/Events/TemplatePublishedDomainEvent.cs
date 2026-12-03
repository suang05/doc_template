using SmkDoc.Domain.Common;

namespace SmkDoc.Domain.Authoring.Events;

public sealed record TemplatePublishedDomainEvent : IDomainEvent
{
    public required Guid EventId { get; init; }

    public required TemplateId TemplateId { get; init; }

    public required TenantId TenantId { get; init; }

    public required string Slug { get; init; }

    public required int VersionNumber { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }
}
