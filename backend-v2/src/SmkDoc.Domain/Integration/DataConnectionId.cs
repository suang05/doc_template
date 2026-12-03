namespace SmkDoc.Domain.Integration;

public readonly record struct DataConnectionId(Guid Value)
{
    public static DataConnectionId New() => new(Guid.CreateVersion7());

    public static explicit operator Guid(DataConnectionId id) => id.Value;

    public static explicit operator DataConnectionId(Guid value) => new(value);

    public override string ToString() => Value.ToString("D");
}
