namespace SmkDoc.Domain.Integration;

public readonly record struct DatasetId(Guid Value)
{
    public static DatasetId New() => new(Guid.CreateVersion7());

    public static explicit operator Guid(DatasetId id) => id.Value;

    public static explicit operator DatasetId(Guid value) => new(value);

    public override string ToString() => Value.ToString("D");
}
