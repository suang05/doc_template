namespace SmkDoc.Domain.Identity;

public readonly record struct UserId(Guid Value)
{
    public static UserId New() => new(Guid.CreateVersion7());

    public static explicit operator Guid(UserId id) => id.Value;

    public static explicit operator UserId(Guid value) => new(value);

    public override string ToString() => Value.ToString("D");
}
