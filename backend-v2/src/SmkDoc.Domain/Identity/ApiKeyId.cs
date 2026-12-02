namespace SmkDoc.Domain.Identity;

public readonly record struct ApiKeyId(Guid Value)
{
    public static ApiKeyId New() => new(Guid.CreateVersion7());

    public static explicit operator Guid(ApiKeyId id) => id.Value;

    public static explicit operator ApiKeyId(Guid value) => new(value);

    public override string ToString() => Value.ToString("D");
}
