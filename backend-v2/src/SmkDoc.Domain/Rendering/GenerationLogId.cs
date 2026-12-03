namespace SmkDoc.Domain.Rendering;

public readonly record struct GenerationLogId(Guid Value)
{
    public static GenerationLogId New() => new(Guid.CreateVersion7());

    public static explicit operator Guid(GenerationLogId id) => id.Value;

    public static explicit operator GenerationLogId(Guid value) => new(value);

    public override string ToString() => Value.ToString("D");
}
