namespace SmkDoc.Domain.Rendering;

public readonly record struct DocumentJobId(Guid Value)
{
    public static DocumentJobId New() => new(Guid.CreateVersion7());

    public static explicit operator Guid(DocumentJobId id) => id.Value;

    public static explicit operator DocumentJobId(Guid value) => new(value);

    public override string ToString() => Value.ToString("D");
}
