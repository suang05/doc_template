namespace SmkDoc.Domain.Rendering;

public readonly record struct DocumentId(Guid Value)
{
    public static DocumentId New() => new(Guid.CreateVersion7());

    public static explicit operator Guid(DocumentId id) => id.Value;

    public static explicit operator DocumentId(Guid value) => new(value);

    public override string ToString() => Value.ToString("D");
}
