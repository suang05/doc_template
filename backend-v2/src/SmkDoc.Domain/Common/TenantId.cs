namespace SmkDoc.Domain.Common;

public readonly record struct TenantId(Guid Value)
{
    public static TenantId Empty => new(Guid.Empty);

    public static TenantId New() => new(Guid.CreateVersion7());

    public static explicit operator Guid(TenantId id) => id.Value;

    public static explicit operator TenantId(Guid value) => new(value);

    public override string ToString() => Value.ToString("D");
}
