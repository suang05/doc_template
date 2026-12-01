using NSubstitute;
using SmkDoc.Application.Common.Behaviors;
using SmkDoc.Application.Common.Interfaces;
using SmkDoc.Application.Common.Models;
using SmkDoc.Domain.Common;
using SmkDoc.Domain.Common.Exceptions;
using SmkDoc.Infrastructure.Persistence;
using SmkDoc.Infrastructure.Security;
using Xunit;

namespace SmkDoc.Tests.Unit.Common;

public sealed class IdempotencyBehaviorTests
{
    private const string Key = "req-001";
    private const string Fingerprint = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    [Fact]
    public async Task Handle_WhenCompletedLeaseExistsWithSameFingerprint_ReplaysCachedResponse()
    {
        var tenantId = TenantId.New();
        var tenantContext = new AsyncLocalTenantContext();
        var store = Substitute.For<IIdempotencyStore>();
        var scope = Substitute.For<IIdempotencyScope>();

        store.TryAcquireOrGetAsync(tenantId, "api:key-1", Key, Fingerprint, Arg.Any<CancellationToken>())
            .Returns(new IdempotencyLeaseResult
            {
                Acquired = false,
                RecordId = Guid.CreateVersion7(),
                Status = IdempotencyStatus.Completed,
                PayloadFingerprint = Fingerprint,
                ResponseJson = "{\"id\":\"doc-42\"}",
            });

        var behavior = new IdempotencyBehavior<SampleCommand, SampleDto>(
            tenantContext, store, scope, PlatformJsonOptions.Default);

        using var _ = tenantContext.BeginTenantScope(tenantId, "api:key-1", ActorType.ApiKey);
        var nextCalled = false;
        var result = await behavior.Handle(
            new SampleCommand(Key, Fingerprint),
            () =>
            {
                nextCalled = true;
                return Task.FromResult(new SampleDto("new"));
            },
            CancellationToken.None);

        Assert.False(nextCalled);
        Assert.Equal("doc-42", result.Id);
    }

    [Fact]
    public async Task Handle_WhenExistingLeaseHasDifferentFingerprint_ThrowsIdempotencyKeyReused()
    {
        var tenantId = TenantId.New();
        var tenantContext = new AsyncLocalTenantContext();
        var store = Substitute.For<IIdempotencyStore>();
        var scope = Substitute.For<IIdempotencyScope>();

        store.TryAcquireOrGetAsync(tenantId, "api:key-1", Key, Fingerprint, Arg.Any<CancellationToken>())
            .Returns(new IdempotencyLeaseResult
            {
                Acquired = false,
                RecordId = Guid.CreateVersion7(),
                Status = IdempotencyStatus.Completed,
                PayloadFingerprint = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
                ResponseJson = "{\"id\":\"doc-42\"}",
            });

        var behavior = new IdempotencyBehavior<SampleCommand, SampleDto>(
            tenantContext, store, scope, PlatformJsonOptions.Default);

        using var _ = tenantContext.BeginTenantScope(tenantId, "api:key-1", ActorType.ApiKey);
        var ex = await Assert.ThrowsAsync<DomainValidationException>(() =>
            behavior.Handle(new SampleCommand(Key, Fingerprint), () => Task.FromResult(new SampleDto("x")), CancellationToken.None));

        Assert.Equal(ErrorCodes.IdempotencyKeyReused, ex.ErrorCode);
    }

    [Fact]
    public async Task Handle_WhenHandlerThrows_ReleasesInProgressLeaseWithCancellationTokenNone()
    {
        var tenantId = TenantId.New();
        var recordId = Guid.CreateVersion7();
        var tenantContext = new AsyncLocalTenantContext();
        var store = Substitute.For<IIdempotencyStore>();
        var scope = Substitute.For<IIdempotencyScope>();

        store.TryAcquireOrGetAsync(tenantId, "api:key-1", Key, Fingerprint, Arg.Any<CancellationToken>())
            .Returns(new IdempotencyLeaseResult
            {
                Acquired = true,
                RecordId = recordId,
                Status = IdempotencyStatus.InProgress,
                PayloadFingerprint = Fingerprint,
            });

        var behavior = new IdempotencyBehavior<SampleCommand, SampleDto>(
            tenantContext, store, scope, PlatformJsonOptions.Default);

        using var _ = tenantContext.BeginTenantScope(tenantId, "api:key-1", ActorType.ApiKey);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            behavior.Handle(
                new SampleCommand(Key, Fingerprint),
                () => throw new InvalidOperationException("boom"),
                CancellationToken.None));

        scope.Received(1).BindActiveRecord(recordId);
        await store.Received(1).ReleaseInProgressAsync(recordId, CancellationToken.None);
        scope.Received(1).Clear();
    }

    private sealed record SampleCommand(string IdempotencyKey, string PayloadFingerprint) : IIdempotentCommand;

    private sealed record SampleDto(string Id);
}
