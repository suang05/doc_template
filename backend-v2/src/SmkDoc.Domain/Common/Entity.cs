namespace SmkDoc.Domain.Common;

public abstract class Entity<TId> where TId : struct
{
    public TId Id { get; protected init; }

    public DateTimeOffset CreatedAt { get; private set; }

    protected void SetCreated(DateTimeOffset now) => CreatedAt = now;
}
