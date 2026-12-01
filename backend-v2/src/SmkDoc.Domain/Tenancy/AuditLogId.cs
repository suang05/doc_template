namespace SmkDoc.Domain.Tenancy;

public readonly record struct AuditLogId(Guid Value)
{
    public static AuditLogId New() => new(Guid.CreateVersion7());

    public static explicit operator Guid(AuditLogId id) => id.Value;

    public static explicit operator AuditLogId(Guid value) => new(value);

    public override string ToString() => Value.ToString("D");
}
