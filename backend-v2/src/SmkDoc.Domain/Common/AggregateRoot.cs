using SmkDoc.Domain.Common.Exceptions;

namespace SmkDoc.Domain.Common;

public abstract class AggregateRoot<TId> : Entity<TId>, IHaveDomainEvents, IConcurrencyAware where TId : struct
{
    private readonly List<IDomainEvent> _domainEvents = [];

    public long Version { get; private set; } = 1;

    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    protected void InitializeRoot(DateTimeOffset now)
    {
        SetCreated(now);
        UpdatedAt = now;
        Version = 1;
    }

    protected void SetUpdated(DateTimeOffset now)
    {
        UpdatedAt = now;
        Version++;
    }

    public void EnsureVersionMatches(long expectedVersion)
    {
        if (Version != expectedVersion)
        {
            throw new ConcurrencyVersionMismatchException(Version, expectedVersion);
        }
    }

    protected void AddDomainEvent(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);

    public void ClearDomainEvents() => _domainEvents.Clear();
}
