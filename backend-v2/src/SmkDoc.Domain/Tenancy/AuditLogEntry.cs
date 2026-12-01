using SmkDoc.Domain.Common;

namespace SmkDoc.Domain.Tenancy;

public sealed record AuditLogEntry
{
    public TenantId? TenantId { get; init; }

    public Guid? ActorId { get; init; }

    public required ActorType ActorType { get; init; }

    public required string CallerIdentity { get; init; }

    public required string Action { get; init; }

    public required string ResourceType { get; init; }

    public required string ResourceId { get; init; }

    public string? TraceId { get; init; }

    public string? MetadataJson { get; init; }
}
