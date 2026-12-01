using Microsoft.Extensions.Time.Testing;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using Xunit;

namespace SmkDoc.Tests.Unit.Common;

public sealed class AggregateRootTests
{
    [Fact]
    public void InitializeRoot_SetsVersionOneAndTimestamps()
    {
        var now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var entity = SampleAggregate.Create("alpha", now);

        Assert.Equal(1, entity.Version);
        Assert.Equal(now, entity.CreatedAt);
        Assert.Equal(now, entity.UpdatedAt);
        Assert.Single(entity.DomainEvents);
    }

    [Fact]
    public void Rename_WhenExpectedVersionMatches_IncrementsVersionAndUpdatesTimestamp()
    {
        var fakeTime = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero));
        var entity = SampleAggregate.Create("alpha", fakeTime.GetUtcNow());

        fakeTime.Advance(TimeSpan.FromMinutes(5));
        entity.Rename("beta", expectedVersion: 1, fakeTime.GetUtcNow());

        Assert.Equal(2, entity.Version);
        Assert.Equal("beta", entity.Name);
        Assert.Equal(fakeTime.GetUtcNow(), entity.UpdatedAt);
    }

    [Fact]
    public void EnsureVersionMatches_WhenStaleVersion_ThrowsConcurrencyVersionMismatchException()
    {
        var now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var entity = SampleAggregate.Create("alpha", now);

        var ex = Assert.Throws<ConcurrencyVersionMismatchException>(() => entity.EnsureVersionMatches(99));
        Assert.Equal(1, ex.ActualVersion);
        Assert.Equal(99, ex.ExpectedVersion);
        Assert.Equal(ErrorCodes.PreconditionFailed, ex.ErrorCode);
    }

    [Fact]
    public void ClearDomainEvents_RemovesAllQueuedEvents()
    {
        var now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var entity = SampleAggregate.Create("alpha", now);

        entity.ClearDomainEvents();

        Assert.Empty(entity.DomainEvents);
    }

    private sealed record SampleCreatedEvent(Guid EventId, DateTimeOffset OccurredAt) : IDomainEvent;

    private sealed class SampleAggregate : AggregateRoot<Guid>
    {
        public string Name { get; private set; } = string.Empty;

        public static SampleAggregate Create(string name, DateTimeOffset now)
        {
            var agg = new SampleAggregate
            {
                Id = Guid.CreateVersion7(),
                Name = Guard.NotNullOrWhiteSpace(name, 100),
            };
            agg.InitializeRoot(now);
            agg.AddDomainEvent(new SampleCreatedEvent(Guid.CreateVersion7(), now));
            return agg;
        }

        public void Rename(string newName, long expectedVersion, DateTimeOffset now)
        {
            EnsureVersionMatches(expectedVersion);
            Name = Guard.NotNullOrWhiteSpace(newName, 100);
            SetUpdated(now);
        }
    }
}
