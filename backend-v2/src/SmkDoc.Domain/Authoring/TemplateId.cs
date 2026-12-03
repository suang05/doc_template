namespace SmkDoc.Domain.Authoring;

public readonly record struct TemplateId(Guid Value)
{
    public static TemplateId New() => new(Guid.CreateVersion7());

    public static explicit operator Guid(TemplateId id) => id.Value;

    public static explicit operator TemplateId(Guid value) => new(value);

    public override string ToString() => Value.ToString("D");
}
