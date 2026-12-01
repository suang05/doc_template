using SmkDoc.Domain.Common;

namespace SmkDoc.Domain.Tenancy;

public sealed class AuditLog : Entity<AuditLogId>
{
    private AuditLog()
    {
    }

    public TenantId? TenantId { get; private set; }

    public Guid? ActorId { get; private set; }

    public ActorType ActorType { get; private set; }

    public string CallerIdentity { get; private set; } = string.Empty;

    public string Action { get; private set; } = string.Empty;

    public string ResourceType { get; private set; } = string.Empty;

    public string ResourceId { get; private set; } = string.Empty;

    public string? TraceId { get; private set; }

    public string? MetadataJson { get; private set; }

    public static AuditLog Create(
        AuditLogEntry entry,
        DateTimeOffset now)
    {
        var log = new AuditLog
        {
            Id = AuditLogId.New(),
            TenantId = entry.TenantId,
            ActorId = entry.ActorId,
            ActorType = entry.ActorType,
            CallerIdentity = Guard.NotNullOrWhiteSpace(entry.CallerIdentity, 150),
            Action = Guard.NotNullOrWhiteSpace(entry.Action, 80),
            ResourceType = Guard.NotNullOrWhiteSpace(entry.ResourceType, 60),
            ResourceId = Guard.NotNullOrWhiteSpace(entry.ResourceId, 100),
            TraceId = Guard.OptionalMaxLength(entry.TraceId, 100),
            MetadataJson = entry.MetadataJson,
        };
        log.SetCreated(now);
        return log;
    }
}
