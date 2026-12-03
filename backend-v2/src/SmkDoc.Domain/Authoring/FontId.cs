namespace SmkDoc.Domain.Authoring;

public readonly record struct FontId(Guid Value)
{
    public static FontId New() => new(Guid.CreateVersion7());

    public static explicit operator Guid(FontId id) => id.Value;

    public static explicit operator FontId(Guid value) => new(value);

    public override string ToString() => Value.ToString("D");
}
